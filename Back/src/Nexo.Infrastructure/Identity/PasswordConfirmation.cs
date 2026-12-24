using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Common;

namespace Nexo.Infrastructure.Identity;

/// <summary>
/// Vuelve a pedir la contraseña de quien ya inició sesión: al guardar la configuración y antes de las acciones críticas. Los
/// fallos cuentan para el bloqueo de la cuenta igual que en el ingreso.
/// </summary>
public sealed class PasswordConfirmation(UserManager<AppUser> users, ISystemDbContext db, ICurrentUser current, IPlatformSettings settings, TimeProvider clock)
{
    /// <summary>Con «Siempre», una confirmación vale para la siguiente acción si se hace enseguida.</summary>
    private static readonly TimeSpan SingleUse = TimeSpan.FromMinutes(1);

    public async Task<Error?> CheckAsync(string? password, CancellationToken ct)
    {
        if (current.UserId is not { } id || await users.FindByIdAsync(id.ToString()) is not { } user) return Error.Unauthorized("auth.no_session", "Ingresa para continuar.");
        if (string.IsNullOrEmpty(password)) return Wrong("Escribe tu contraseña.");
        LockoutRules.Apply(users, settings);
        if (await users.IsLockedOutAsync(user)) return Error.Conflict("password.locked", "Demasiados intentos. Espera unos minutos y vuelve a intentarlo.");
        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.Security, null, clock.GetUtcNow(), user.Id, user.FullName, "password.rejected",
                $"{user.FullName} escribió una contraseña incorrecta al confirmar una acción.", "User", user.Id.ToString(), detail: new AuditDetail { Object = user.Email, Result = "Rechazado" }));
            await db.SaveChangesAsync(ct);
            return Wrong("La contraseña no es correcta.");
        }
        await users.ResetAccessFailedCountAsync(user);
        if (current.SessionId is { } sid)
        {
            var now = clock.GetUtcNow();
            await db.Sessions.Where(s => s.Id == sid).ExecuteUpdateAsync(s => s.SetProperty(x => x.PasswordConfirmedAt, now), ct);
        }
        return null;
    }

    /// <summary>Falso si la acción crítica necesita la contraseña. No pide nada hasta que se guarda «Acceso y seguridad».</summary>
    public async Task<bool> IsRecentAsync(CancellationToken ct)
    {
        if (!settings.IsSaved<SecuritySettings>()) return true;
        if (current.SessionId is not { } sid) return false;
        var minutes = settings.Read<SecuritySettings>().ReauthMinutes;
        var since = clock.GetUtcNow() - (minutes == 0 ? SingleUse : TimeSpan.FromMinutes(minutes));
        var recent = db.Sessions.Where(s => s.Id == sid && s.PasswordConfirmedAt >= since);
        return minutes == 0 ? await recent.ExecuteUpdateAsync(s => s.SetProperty(x => x.PasswordConfirmedAt, (DateTimeOffset?)null), ct) > 0 : await recent.AnyAsync(ct);
    }

    private static Error Wrong(string text) => Error.Validation("password.invalid", text) with { Details = new Dictionary<string, string[]> { ["password"] = [text] } };
}

internal static class LockoutRules
{
    /// <summary>Identity lee el máximo de sus opciones, que son únicas en la aplicación; se actualizan antes de contar un fallo.</summary>
    public static void Apply(UserManager<AppUser> users, IPlatformSettings settings) =>
        users.Options.Lockout.MaxFailedAccessAttempts = settings.IsSaved<SecuritySettings>() ? settings.Read<SecuritySettings>().Attempts : SecuritySettings.UnsavedAttempts;
}
