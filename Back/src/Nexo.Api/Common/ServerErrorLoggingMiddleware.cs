using System.Security.Claims;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Api.Common;

internal sealed class ServerErrorLoggingMiddleware(RequestDelegate next, ILogger<ServerErrorLoggingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, NexoDbContext db, TimeProvider clock)
    {
        try
        {
            await next(context);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            try
            {
                var companyId = ParseClaim(context.User.FindFirstValue("company_id"));
                var userId = ParseClaim(context.User.FindFirstValue("sub") ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier));
                var endpoint = context.Request.Path.Value ?? "/";
                if (endpoint.Length > 300) endpoint = endpoint[..300];
                var message = $"{exception.GetType().Name}: {exception.Message}";
                if (message.Length > 1000) message = message[..1000];
                db.ServerErrors.Add(ServerError.Create(clock.GetUtcNow(), endpoint, message, companyId, userId));
                await db.SaveChangesAsync(CancellationToken.None);
            }
            catch (Exception loggingError)
            {
                logger.LogError(loggingError, "No se pudo guardar el registro de error 500 para {Path}", context.Request.Path);
            }

            throw;
        }
    }

    private static Guid? ParseClaim(string? value) => Guid.TryParse(value, out var id) ? id : null;
}
