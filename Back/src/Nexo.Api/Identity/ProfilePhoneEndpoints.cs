using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Nexo.Application.Common;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Identity;

public interface IProfilePhoneSender
{
    bool Enabled { get; }
    Task<bool> Send(string phone, string code, CancellationToken ct);
}

internal sealed class DisabledPhoneSender : IProfilePhoneSender
{
    public bool Enabled => false;
    public Task<bool> Send(string phone, string code, CancellationToken ct) => Task.FromResult(false);
}

internal sealed class WhatsAppProfilePhoneSender(HttpClient http, IConfiguration configuration)
    : WhatsAppTransport(http, configuration.GetSection("WhatsApp:ProfileVerification")), IProfilePhoneSender
{
    public Task<bool> Send(string phone, string code, CancellationToken ct)
    {
        var parameter = new[] { new { type = "text", text = code } };
        return SendTemplate(phone, [
            new { type = "body", parameters = parameter },
            new { type = "button", sub_type = "url", index = "0", parameters = parameter }
        ], ct);
    }
}

internal sealed class OrderWhatsApp(HttpClient http, IConfiguration configuration)
    : WhatsAppTransport(http, configuration.GetSection("WhatsApp:ServiceOrders"))
{
    public Task<bool> Notify(string phone, string company, string code, string title, string url, CancellationToken ct) =>
        SendTemplate(phone, [new { type = "body", parameters = new[] { company, code, title, url }.Select(text => new { type = "text", text }) }], ct);
}

internal abstract class WhatsAppTransport(HttpClient http, IConfigurationSection settings)
{

    public bool Enabled =>
        settings["SenderId"] is { Length: > 0 } id && id.All(char.IsAsciiDigit) &&
        settings["GraphVersion"] is { Length: > 1 } version && version[0] == 'v' &&
        version[1..].All(c => char.IsAsciiDigit(c) || c == '.') &&
        !string.IsNullOrWhiteSpace(settings["AccessToken"]) && !string.IsNullOrWhiteSpace(settings["Template"]);

    protected async Task<bool> SendTemplate(string phone, object[] components, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://graph.facebook.com/{settings["GraphVersion"]}/{settings["SenderId"]}/messages");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings["AccessToken"]);
        request.Content = JsonContent.Create(new
        {
            messaging_product = "whatsapp",
            to = phone.TrimStart('+'),
            type = "template",
            template = new
            {
                name = settings["Template"],
                language = new { code = settings["Language"] ?? "es" },
                components,
            },
        });
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return false; }
    }
}

internal static class ProfilePhoneEndpoints
{
    private sealed record PhoneRequest(string? Telefono);
    private sealed record VerifyRequest(string? Codigo);
    private sealed record Challenge(string Phone, string ProtectedCode, DateTimeOffset Issued, int Attempts);

    public static void MapProfilePhone(this RouteGroupBuilder group)
    {
        group.MapPost("/telefono", RequestCode);
        group.MapPost("/telefono/verificar", Verify);
    }

    private static async Task<IResult> RequestCode(PhoneRequest request, UserManager<AppUser> users, ICurrentUser current,
        IDataProtectionProvider protection, IProfilePhoneSender sender, TimeProvider clock, CancellationToken ct)
    {
        var user = await Find(users, current);
        if (user is null) return Results.Unauthorized();
        var input = request.Telefono?.Trim() ?? "";
        if (!input.All(c => char.IsAsciiDigit(c) || char.IsWhiteSpace(c) || c == '+'))
            return Invalid("Escribe 9 dígitos que empiecen en 9.");
        var local = string.Concat(input.Where(c => !char.IsWhiteSpace(c)));
        if (local.StartsWith("+593", StringComparison.Ordinal)) local = local[4..];
        if (local.Length != 9 || local[0] != '9' || !local.All(char.IsAsciiDigit))
            return Invalid("Escribe 9 dígitos que empiecen en 9.");
        if (!sender.Enabled)
            return Results.Problem(statusCode: 503, detail: "El envío de códigos por WhatsApp aún no está configurado.");
        var phone = "+593" + local;
        var now = clock.GetUtcNow();
        var pending = Read(user);
        if (pending is not null && now - pending.Issued < TimeSpan.FromMinutes(1))
            return Results.Problem(statusCode: 429, detail: "Espera un minuto antes de solicitar otro código.");
        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        var protector = Protector(protection, user);
        user.PhoneVerification = JsonSerializer.Serialize(new Challenge(phone, protector.Protect(code), now, 0));
        if (!(await users.UpdateAsync(user)).Succeeded) return Conflict();
        return await sender.Send(phone, code, ct)
            ? Results.Ok(new { enviado = true })
            : Results.Problem(statusCode: 503, detail: "WhatsApp no aceptó el envío del código. Inténtalo más tarde.");
    }

    private static async Task<IResult> Verify(VerifyRequest request, UserManager<AppUser> users, ICurrentUser current,
        IDataProtectionProvider protection, TimeProvider clock)
    {
        var user = await Find(users, current);
        if (user is null) return Results.Unauthorized();
        var challenge = Read(user);
        var now = clock.GetUtcNow();
        if (challenge is null || now - challenge.Issued >= TimeSpan.FromMinutes(10) || challenge.Attempts >= 5)
            return Invalid("El código venció o agotaste los intentos. Solicita uno nuevo.");
        if (request.Codigo is not { Length: 6 } code || !code.All(char.IsAsciiDigit))
            return Invalid("Escribe un código de 6 dígitos.");
        string expected;
        try { expected = Protector(protection, user).Unprotect(challenge.ProtectedCode); }
        catch (CryptographicException) { return Invalid("El código venció. Solicita uno nuevo."); }
        if (!CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(code), System.Text.Encoding.ASCII.GetBytes(expected)))
        {
            user.PhoneVerification = JsonSerializer.Serialize(challenge with { Attempts = challenge.Attempts + 1 });
            if (!(await users.UpdateAsync(user)).Succeeded) return Conflict();
            return Invalid(challenge.Attempts == 4 ? "Agotaste los intentos. Solicita un código nuevo." : "El código no coincide.");
        }
        user.PhoneNumber = challenge.Phone;
        user.PhoneNumberConfirmed = true;
        user.WhatsAppVerifiedAt = now;
        user.PhoneVerification = null;
        return (await users.UpdateAsync(user)).Succeeded
            ? Results.Ok(new { telefono = user.PhoneNumber, verificado = true })
            : Conflict();
    }

    private static Challenge? Read(AppUser user) => user.PhoneVerification is { } value
        ? JsonSerializer.Deserialize<Challenge>(value) : null;

    private static IDataProtector Protector(IDataProtectionProvider provider, AppUser user) =>
        provider.CreateProtector("Nexo.ProfilePhone", user.Id.ToString());

    private static Task<AppUser?> Find(UserManager<AppUser> users, ICurrentUser current) =>
        !current.IsSupportSession && current.UserId is { } id ? users.FindByIdAsync(id.ToString()) : Task.FromResult<AppUser?>(null);

    private static IResult Invalid(string message) => Results.Problem(statusCode: 400, detail: message);
    private static IResult Conflict() => Results.Problem(statusCode: 409, detail: "Tu perfil cambió. Inténtalo de nuevo.");
}
