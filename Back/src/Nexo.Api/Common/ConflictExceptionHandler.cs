using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Nexo.Api.Common;

/// <summary>Responde 503 si S3 no entrega un archivo. Convierte choques de concurrencia y duplicados de la base de datos en 409 con mensaje en español.</summary>
internal sealed class ConflictExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is Nexo.Application.Common.FileStoreException)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            var unavailable = new ProblemDetails { Status = 503, Title = "Fotos no disponibles", Detail = "No pudimos abrir las fotos en este momento. Intenta de nuevo en unos minutos." };
            unavailable.Extensions["code"] = "files.unavailable";
            return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = unavailable, Exception = exception });
        }

        var detail = exception switch
        {
            DbUpdateConcurrencyException => "Otra persona modificó estos datos al mismo tiempo. Actualiza la pantalla e intenta de nuevo.",
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } =>
                "Ya existe un registro con esos datos.",
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.CheckViolation } } =>
                "La operación dejaría datos inválidos (por ejemplo, stock negativo). Actualiza la pantalla e intenta de nuevo.",
            _ => null,
        };
        if (detail is null) return false;

        context.Response.StatusCode = StatusCodes.Status409Conflict;
        var problem = new ProblemDetails { Status = 409, Title = "Conflicto", Detail = detail };
        problem.Extensions["code"] = "data.conflict";
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem, Exception = exception });
    }
}
