using System.Globalization;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;

namespace Nexo.Infrastructure.Identity;

/// <summary>Reglas de «Acceso y seguridad». Ninguna se aplica hasta que un superadministrador guarda ese apartado.</summary>
public static class PlatformAccessRules
{
    /// <summary>Lo que puede tardar el navegador en renovar una sesión que sí está en uso.</summary>
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(16);

    public static Error NetworkError => Error.Forbidden("auth.network_not_allowed", "Esta red no está permitida para la administración de la plataforma.");
    public static Error TwoFactorError => Error.Forbidden("auth.two_factor_required", "Activa la verificación en dos pasos en Mi perfil para continuar.");

    public static bool NetworkAllowed(IPlatformSettings settings, string? address) =>
        !settings.IsSaved<SecuritySettings>() || AllowedNetworks.Allows(settings.Read<SecuritySettings>().Networks, IPAddress.TryParse(address, out var ip) ? ip : null);

    /// <summary>
    /// El navegador cierra la sesión a los minutos exactos; esto cubre una pestaña cerrada o un equipo suspendido. La sesión de
    /// soporte tiene su propio vencimiento.
    /// </summary>
    public static bool IdleTooLong(IPlatformSettings settings, UserSession session, DateTimeOffset now)
    {
        if (!settings.IsSaved<SecuritySettings>() || session.SupportGrantId is not null) return false;
        var rules = settings.Read<SecuritySettings>();
        return now - session.LastRefreshedAt > TimeSpan.FromMinutes(session.CompanyId is null ? rules.IdleMinutes : rules.CompanyIdleMinutes) + RefreshMargin;
    }

    /// <summary>Si a esta cuenta le toca la verificación en dos pasos y desde cuándo.</summary>
    public static DateOnly? TwoFactorFrom(IPlatformSettings settings, bool platformAdmin, bool owner)
    {
        if (!settings.IsSaved<SecuritySettings>()) return null;
        var rules = settings.Read<SecuritySettings>();
        return platformAdmin || owner && rules.OwnersTwoFactor ? rules.TwoFactorFrom : null;
    }
}

/// <summary>Avisa por correo del ingreso desde un dispositivo nuevo. Va aparte para que un servidor de correo lento no demore el ingreso.</summary>
public sealed partial class NewDeviceNotice(IServiceScopeFactory scopes, IPlatformSettings settings, ILogger<NewDeviceNotice> logger)
{
    public void Send(AppUser user, string device, string? address, DateTimeOffset at)
    {
        if (!settings.IsSaved<SecuritySettings>() || !settings.Read<SecuritySettings>().NewDeviceEmail || user.Email is not { } to) return;
        var message = new EmailMessage(to, "Entraste desde un dispositivo nuevo", "Entraste desde un dispositivo nuevo",
            ["Alguien inició sesión con tu cuenta. Si fuiste tú, no tienes que hacer nada.", "Si no fuiste tú, cambia tu contraseña en Mi perfil y cierra las otras sesiones."])
        {
            Preheader = $"Ingreso desde {device}", Greeting = $"Hola, {user.FullName}:",
            Details = [new("Dispositivo", device), new("Fecha", at.ToOffset(TimeSpan.FromHours(-5)).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)), new("IP", address ?? "—")],
        };
        _ = Task.Run(async () =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IEmailSender>().SendAsync(message, timeout.Token);
            }
            catch (Exception ex) { LogFailed(ex); }
        });
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo avisar del dispositivo nuevo")]
    private partial void LogFailed(Exception ex);
}
