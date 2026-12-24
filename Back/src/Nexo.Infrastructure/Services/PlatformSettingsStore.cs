using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Infrastructure.Services;

/// <summary>
/// Configuración guardada desde Nexo. Se lee en cada petición y en cada correo, así que queda en memoria hasta que se guarda un
/// cambio, o 30 segundos por si otra instancia o <c>nexo.sh</c> tocaron la base.
/// </summary>
public sealed partial class PlatformSettingsStore(IServiceScopeFactory scopes, IDataProtectionProvider protection, TimeProvider clock, ILogger<PlatformSettingsStore> logger)
    : IPlatformSettings
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(30);

    private sealed record Row(string Data, string? Secret);
    private sealed record Snapshot(DateTimeOffset At, IReadOnlyDictionary<string, Row> Rows);
    private volatile Snapshot? _snapshot;

    public T Read<T>() where T : class, IPlatformSection, new() =>
        Rows().TryGetValue(T.Section, out var row) ? JsonSerializer.Deserialize<T>(row.Data, Json) ?? new T() : new T();

    public bool IsSaved<T>() where T : class, IPlatformSection, new() => Rows().ContainsKey(T.Section);

    public string? Secret<T>() where T : class, IPlatformSection, new()
    {
        if (!Rows().TryGetValue(T.Section, out var row) || row.Secret is null) return null;
        try { return Protector(T.Section).Unprotect(row.Secret); }
        catch (CryptographicException ex)
        {
            // Pasa si se restaura una base sin sus claves (/keys). Hay que volver a escribir el secreto.
            LogUnreadable(ex, T.Section);
            return null;
        }
    }

    public string Protect(string section, string secret) => Protector(section).Protect(secret);

    public void Reload() => _snapshot = null;

    private IDataProtector Protector(string section) => protection.CreateProtector("PlatformSettings", section);

    private IReadOnlyDictionary<string, Row> Rows()
    {
        var now = clock.GetUtcNow();
        if (_snapshot is { } current && now - current.At < Fresh) return current.Rows;
        using var scope = scopes.CreateScope();
        var db = (NexoDbContext)scope.ServiceProvider.GetRequiredService<ISystemDbContext>();
        var rows = db.PlatformSections.AsNoTracking().ToDictionary(s => s.Section, s => new Row(s.Data, s.Secret));
        _snapshot = new(now, rows);
        return rows;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "No se pudo descifrar el secreto guardado de «{Section}»")]
    private partial void LogUnreadable(Exception ex, string section);
}

/// <summary>Servidor de correo en uso: el guardado desde Nexo o, si no hay, el de <c>EMAIL_*</c>.</summary>
public sealed class MailServer(IPlatformSettings settings, IOptions<EmailOptions> environment)
{
    public bool IsFromSettings => settings.IsSaved<MailSettings>();
    public EmailOptions Environment => environment.Value;

    public EmailOptions Current => IsFromSettings ? From(settings.Read<MailSettings>(), settings.Secret<MailSettings>()) : environment.Value;

    /// <summary>A dónde llegan las respuestas cuando el correo no trae su propia dirección.</summary>
    public string? ReplyTo => IsFromSettings && settings.Read<MailSettings>().ReplyTo is { Length: > 0 } reply ? reply : null;

    public static EmailOptions From(MailSettings mail, string? password) => new()
    {
        Mode = EmailMode.Smtp, Host = mail.Host, Port = mail.Port, Security = mail.Security, UserName = mail.UserName, Password = password,
        FromAddress = mail.FromAddress, FromName = mail.FromName,
    };
}

/// <summary>Conexión SMTP. La usan los envíos y «Probar conexión», para que la prueba diga lo mismo que pasará al enviar.</summary>
public static class SmtpSession
{
    public static async Task OpenAsync(MailKit.Net.Smtp.SmtpClient client, EmailOptions o, CancellationToken ct)
    {
        var security = Enum.TryParse<MailKit.Security.SecureSocketOptions>(o.Security, true, out var s) ? s : MailKit.Security.SecureSocketOptions.None;
        await client.ConnectAsync(o.Host, o.Port, security, ct);
        if (!string.IsNullOrWhiteSpace(o.UserName)) await client.AuthenticateAsync(o.UserName, o.Password ?? "", ct);
    }
}

public static class PersonalSettings
{
    public static async Task<T> ReadAsync<T>(NexoDbContext db, Guid user, CancellationToken ct) where T : class, IPlatformSection, new()
    {
        var section = T.Section;
        var data = await db.PlatformUserSettings.AsNoTracking().Where(s => s.UserId == user && s.Section == section).Select(s => s.Data).FirstOrDefaultAsync(ct);
        return data is null ? new T() : JsonSerializer.Deserialize<T>(data, PlatformSettingsStore.Json) ?? new T();
    }
}
