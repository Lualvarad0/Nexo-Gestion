using System.Security.Claims;
using Nexo.Api.Common;
using Nexo.Domain.Common;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Identity;

/// <summary>Con un token de soporte solo se puede consultar. Las únicas escrituras permitidas manejan la propia sesión.</summary>
internal sealed class SupportReadOnlyAccess(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, SupportSessions support)
    {
        var method = context.Request.Method;
        var path = context.Request.Path;
        if (!Guid.TryParse(context.User.FindFirstValue(NexoClaims.SupportGrant), out var grant))
        {
            await next(context);
            return;
        }
        if (!HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) && !HttpMethods.IsOptions(method) &&
            path != "/api/v1/auth/support/end" && path != "/api/v1/auth/support/extend" && path != "/api/v1/auth/logout" && path != "/api/v1/auth/refresh")
        {
            await Error.Forbidden("support.read_only", "Modo solo lectura: no se pueden hacer cambios en soporte.").ToProblem().ExecuteAsync(context);
            return;
        }
        await next(context);
        // Se cuentan las consultas a datos de la empresa, no las que mantienen la propia sesión.
        if (HttpMethods.IsGet(method) && context.Response.StatusCode == StatusCodes.Status200OK && path.StartsWithSegments("/api") &&
            !path.StartsWithSegments("/api/v1/auth"))
            await support.CountReadAsync(grant, CancellationToken.None);
    }
}
