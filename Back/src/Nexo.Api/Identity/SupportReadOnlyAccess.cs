using System.Security.Claims;
using Nexo.Api.Common;
using Nexo.Domain.Common;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Identity;

internal sealed class SupportReadOnlyAccess(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        var path = context.Request.Path;
        if (context.User.FindFirstValue(NexoClaims.SupportGrant) is not null &&
            context.User.FindFirstValue(NexoClaims.SupportReadOnly) != "false" &&
            !HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) && !HttpMethods.IsOptions(method) &&
            path != "/api/v1/auth/support/end" && path != "/api/v1/auth/support/extend" && path != "/api/v1/auth/logout" && path != "/api/v1/auth/refresh")
        {
            await Error.Forbidden("support.read_only", "Esta sesión es de solo lectura.").ToProblem().ExecuteAsync(context);
            return;
        }
        await next(context);
    }
}
