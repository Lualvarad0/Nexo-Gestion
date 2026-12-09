using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;

namespace Nexo.Api.Modules;

internal sealed class InventoryCountAccess(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ICurrentUser user, ITenantContext tenant, IAppDbContext db, TimeProvider clock)
    {
        if (user.UserId is not { } member || tenant.CompanyId is null || user.IsSupportSession ||
            (!context.Request.Path.StartsWithSegments("/api") && !context.Request.Path.StartsWithSegments("/hubs")))
        {
            await next(context);
            return;
        }

        var path = context.Request.Path.Value?.TrimEnd('/') ?? "";
        if (path is "/api/v1/auth/session" or "/api/v1/auth/logout" or "/api/v1/auth/refresh")
        {
            await next(context);
            return;
        }
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(clock.GetUtcNow(), "America/Guayaquil").DateTime);
        var assigned = db.InventoryCounts.AsNoTracking().Where(c => c.ScheduledFor == today && c.CounterUserId == member && c.Status != Nexo.Domain.Inventory.CountStatus.Cancelled);
        if (!await assigned.AnyAsync(context.RequestAborted))
        {
            await next(context);
            return;
        }

        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var allowed = false;
        if (parts.Length >= 4 && path.StartsWith("/api/v1/inventory/counts", StringComparison.OrdinalIgnoreCase) &&
            parts[3].Equals("counts", StringComparison.OrdinalIgnoreCase))
        {
            allowed = parts.Length == 4 && HttpMethods.IsGet(context.Request.Method);
            if (parts.Length is 5 or 6 && Guid.TryParse(parts[4], out var count))
            {
                var actionAllowed = parts.Length == 5 ? HttpMethods.IsGet(context.Request.Method) :
                    (parts[5] == "lines" && HttpMethods.IsPut(context.Request.Method)) ||
                    (parts[5] is "begin" or "submit" && HttpMethods.IsPost(context.Request.Method));
                allowed = actionAllowed && await assigned.AnyAsync(c => c.Id == count, context.RequestAborted);
            }
        }
        if (!allowed)
        {
            await Results.Problem(statusCode: 403, detail: "Hoy tienes un conteo asignado. Usa el apartado Conteo de inventario.",
                extensions: new Dictionary<string, object?> { ["code"] = "count.only" }).ExecuteAsync(context);
            return;
        }

        context.User.AddIdentity(new ClaimsIdentity([new Claim("nexo_count_only", "true")]));
        await next(context);
    }
}