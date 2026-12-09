using ImageMagick;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Service;
using Nexo.Domain.Common;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Infrastructure.Services;

public sealed class IntakeTransaction(IAppDbContext context) : IIntakeTransaction
{
    public async Task<T> RunAsync<T>(Guid company, Func<CancellationToken, Task<T>> action, CancellationToken ct)
    {
        var db = (NexoDbContext)context;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var key = "nexo.service.order:" + company.ToString("N");
        await db.Database.ExecuteSqlInterpolatedAsync($"select pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        var result = await action(ct);
        await tx.CommitAsync(ct);
        return result;
    }
}

public sealed class IntakeCryptography(IDataProtectionProvider provider) : IIntakeCryptography
{
    private IDataProtector For(Guid company, Guid order, string key) => provider.CreateProtector("Nexo.OrdenSecretos")
        .CreateProtector(company.ToString("N")).CreateProtector(order.ToString("N")).CreateProtector(key);

    public string Encrypt(Guid company, Guid order, string field, string clear) => For(company, order, field).Protect(clear);
    public string Decrypt(Guid company, Guid order, string field, string encrypted) => For(company, order, field).Unprotect(encrypted);
}

public sealed class IntakeImages : IIntakeImages
{
    public const int MaxBytes = 10 * 1024 * 1024;
    private static readonly Error Invalid = Error.Validation("intake.image", "Adjunta una imagen JPEG, PNG, WebP o HEIC válida de hasta 10 MB.");

    public Result<IntakeImagePayload> Resize(byte[] content, bool signature = false)
    {
        var format = Detect(content);
        if (content.Length is <= 0 or > MaxBytes || format is null || signature && format != MagickFormat.Png) return Invalid;
        try
        {
            var settings = new MagickReadSettings { Format = format.Value, FrameIndex = 0, FrameCount = 1 };
            var info = new MagickImageInfo(content, settings);
            if (info.Width is 0 or > 12000 || info.Height is 0 or > 12000 || (ulong)info.Width * info.Height > 48_000_000)
                return Error.Validation("intake.image_dimensions", "La imagen supera las dimensiones admitidas.");
            using var image = new MagickImage(content, settings);
            image.AutoOrient();
            image.Resize(new MagickGeometry(1600, 1600) { Greater = true });
            image.Strip();
            if (!signature)
            {
                image.BackgroundColor = MagickColors.White;
                image.Alpha(AlphaAction.Remove);
                image.ColorSpace = ColorSpace.sRGB;
                image.Quality = 80;
            }
            var bytes = image.ToByteArray(signature ? MagickFormat.Png : MagickFormat.Jpeg);
            return new IntakeImagePayload(bytes, signature ? "image/png" : "image/jpeg", (int)image.Width, (int)image.Height);
        }
        catch (MagickException) { return Invalid; }
    }

    private static MagickFormat? Detect(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(new byte[] { 0xff, 0xd8, 0xff })) return MagickFormat.Jpeg;
        if (bytes.StartsWith(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a })) return MagickFormat.Png;
        if (bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes[8..].StartsWith("WEBP"u8)) return MagickFormat.WebP;
        if (bytes.Length >= 16 && bytes[4..8].SequenceEqual("ftyp"u8) &&
            (bytes[8..12].SequenceEqual("heic"u8) || bytes[8..12].SequenceEqual("heix"u8) ||
             bytes[8..12].SequenceEqual("mif1"u8) || bytes[8..12].SequenceEqual("msf1"u8))) return MagickFormat.Heic;
        return null;
    }
}

