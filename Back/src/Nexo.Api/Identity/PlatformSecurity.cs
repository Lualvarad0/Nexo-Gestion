using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Identity;
using Nexo.Infrastructure.Identity;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Api.Identity;

/// <summary>
/// Aplica las redes permitidas y la verificación en dos pasos obligatoria a las sesiones ya abiertas. Quien debe activar la
/// verificación solo puede usar su sesión y Mi perfil hasta hacerlo.
/// </summary>
internal sealed class PlatformSecurityAccess(RequestDelegate next)
{
    private static readonly string[] Always = ["/api/v1/auth", "/api/v1/profile", "/api/perfil", "/api/v1/public"];

    public async Task InvokeAsync(HttpContext context, IPlatformSettings settings, ISystemDbContext db, TimeProvider clock)
    {
        var user = context.User;
        var admin = user.HasClaim(NexoClaims.PlatformAdmin, "true") || user.FindFirstValue(NexoClaims.SupportGrant) is not null;
        if (user.Identity?.IsAuthenticated != true || !settings.IsSaved<SecuritySettings>())
        {
            await next(context);
            return;
        }
        if (admin && !PlatformAccessRules.NetworkAllowed(settings, context.Connection.RemoteIpAddress?.ToString())
            && context.Request.Path != "/api/v1/auth/logout" && context.Request.Path != "/api/v1/auth/support/end")
        {
            await PlatformAccessRules.NetworkError.ToProblem().ExecuteAsync(context);
            return;
        }
        var owner = !admin && user.FindFirstValue(NexoClaims.Role) == nameof(CompanyRole.CompanyOwner);
        if (PlatformAccessRules.TwoFactorFrom(settings, admin, owner) is { } from && DateRules.Today(clock) >= from
            && !Always.Any(path => context.Request.Path.StartsWithSegments(path))
            && Guid.TryParse(user.FindFirstValue(NexoClaims.Subject), out var id)
            && !await ((NexoDbContext)db).Users.AnyAsync(u => u.Id == id && u.TwoFactorEnabled, context.RequestAborted))
        {
            await PlatformAccessRules.TwoFactorError.ToProblem().ExecuteAsync(context);
            return;
        }
        await next(context);
    }
}

internal static class RecentPassword
{
    /// <summary>Cabecera con la que el navegador sabe que debe pedir la contraseña y repetir la petición.</summary>
    public const string Header = "X-Nexo-Confirm";

    public static RouteHandlerBuilder RequireRecentPassword(this RouteHandlerBuilder route) => route.AddEndpointFilter(async (context, next) =>
    {
        var http = context.HttpContext;
        if (await http.RequestServices.GetRequiredService<PasswordConfirmation>().IsRecentAsync(http.RequestAborted)) return await next(context);
        http.Response.Headers[Header] = "password";
        return Domain.Common.Error.Forbidden("auth.confirm_password", "Confirma tu contraseña para continuar.").ToProblem();
    });
}
