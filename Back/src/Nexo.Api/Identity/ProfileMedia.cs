using ImageMagick;
using Microsoft.AspNetCore.Identity;
using Nexo.Application.Common;
using Nexo.Application.Service;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Identity;

internal static class ProfileMedia
{
    private const int Limit = 2 * 1024 * 1024;

    public static void MapProfileMedia(this RouteGroupBuilder group)
    {
        group.MapPost("/foto", (HttpRequest request, UserManager<AppUser> users, ICurrentUser current, IIntakeImages images, IFileStore store, CancellationToken ct) =>
            Save(request, users, current, images, store, false, ct));
        group.MapPut("/firma", (HttpRequest request, UserManager<AppUser> users, ICurrentUser current, IIntakeImages images, IFileStore store, CancellationToken ct) =>
            Save(request, users, current, images, store, true, ct));
        group.MapDelete("/foto", (UserManager<AppUser> users, ICurrentUser current, IFileStore store) => Store(users, current, store, false, null));
        group.MapDelete("/firma", (UserManager<AppUser> users, ICurrentUser current, IFileStore store) => Store(users, current, store, true, null));
    }

    private static async Task<IResult> Save(HttpRequest request, UserManager<AppUser> users, ICurrentUser current,
        IIntakeImages images, IFileStore store, bool signature, CancellationToken ct)
    {
        if (!request.HasFormContentType || request.ContentLength > Limit + 8192)
            return Invalid();
        IFormCollection fields;
        try { fields = await request.ReadFormAsync(ct); }
        catch (InvalidDataException) { return Invalid(); }
        var file = fields.Files.GetFile("archivo");
        if (fields.Files.Count != 1 || file is null || file.Length is <= 0 or > Limit) return Invalid();
        await using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, ct);
        var processed = images.Resize(buffer.ToArray(), signature);
        if (processed.IsFailure) return Invalid();

        try
        {
            using var image = new MagickImage(processed.Value.Bytes);
            if (signature)
            {
                image.Trim();
            }
            else
            {
                var side = Math.Min(image.Width, image.Height);
                image.Crop(side, side, Gravity.Center);
                image.Resize(400, 400);
            }
            image.Strip();
            var bytes = image.ToByteArray(signature ? MagickFormat.Png : MagickFormat.Jpeg);
            var value = $"data:{processed.Value.Mime};base64,{Convert.ToBase64String(bytes)}";
            return await Store(users, current, store, signature, value);
        }
        catch (MagickException) { return Invalid(); }
    }

    private static IResult Invalid() => Results.Problem(statusCode: 400, detail: "Adjunta una imagen válida de hasta 2 MB.");

    private static async Task<IResult> Store(UserManager<AppUser> users, ICurrentUser current, IFileStore store, bool signature, string? value)
    {
        var user = current.UserId is { } id ? await users.FindByIdAsync(id.ToString()) : null;
        if (user is null) return Results.Unauthorized();
        var replaced = signature ? null : user.ProfilePhotoKey;
        if (signature) user.ProfileSignature = value;
        else (user.ProfilePhoto, user.ProfilePhotoKey) = (value, null);
        var saved = await users.UpdateAsync(user);
        if (saved.Succeeded) await store.DeleteAsync(replaced);
        return saved.Succeeded ? Results.Ok(new { value })
            : Results.Problem(statusCode: 409, detail: "Tu perfil cambió. Vuelve a cargarlo antes de guardar.");
    }
}
