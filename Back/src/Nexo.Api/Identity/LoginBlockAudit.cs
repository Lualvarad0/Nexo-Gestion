using Microsoft.Extensions.Caching.Memory;
using Nexo.Application.Common;
using Nexo.Domain.Common;

namespace Nexo.Api.Identity;

/// <summary>Anota una vez por minuto y por IP que el límite de intentos frenó el inicio de sesión.</summary>
internal static class LoginBlockAudit
{
    public static async Task RecordAsync(HttpContext http, CancellationToken ct)
    {
        if (!http.Request.Path.Equals("/api/v1/auth/login", StringComparison.OrdinalIgnoreCase)) return;
        var ip = http.Connection.RemoteIpAddress?.ToString() ?? "desconocida";
        var cache = http.RequestServices.GetRequiredService<IMemoryCache>();
        var key = "login-blocked:" + ip;
        if (cache.TryGetValue(key, out _)) return;
        cache.Set(key, true, TimeSpan.FromMinutes(1));
        try
        {
            var db = http.RequestServices.GetRequiredService<ISystemDbContext>();
            db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.Security, null, http.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow(),
                null, "Sistema", "login.blocked", $"Bloqueó por 1 minuto los inicios de sesión desde {ip}.", "IpAddress", ip.Length > 64 ? ip[..64] : ip,
                detail: new AuditDetail { Object = $"la IP {ip}", Result = "Bloqueada 1 min", Automatic = true, Reason = "Demasiados intentos en un minuto" }));
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(LoginBlockAudit))
                .LogWarning(ex, "No se pudo anotar el bloqueo de intentos.");
        }
    }
}
