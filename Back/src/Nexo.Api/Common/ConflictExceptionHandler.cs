using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Nexo.Api.Common;

/// <summary>Convierte choques de concurrencia y duplicados de la base de datos en 409 con mensaje en español.</summary>
internal sealed class ConflictExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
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
