using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Nexo.Application.Common;
using Nexo.Domain.Common;

namespace Nexo.Api.Common;

/// <summary>Convierte resultados de los casos de uso en respuestas HTTP con ProblemDetails en español.</summary>
public static class ResultExtensions
{
    public static IResult ToHttp<T>(this Result<T> result) =>
        result.IsSuccess ? (result.Value is Done ? TypedResults.NoContent() : TypedResults.Ok(result.Value)) : result.Error!.ToProblem();

    public static IResult ToProblem(this Error error)
    {
        var (status, title) = error.Type switch
        {
            ErrorType.NotFound => (StatusCodes.Status404NotFound, "No encontrado"),
            ErrorType.Conflict => (StatusCodes.Status409Conflict, "Conflicto"),
            ErrorType.Forbidden => (StatusCodes.Status403Forbidden, "Acceso denegado"),
            ErrorType.Unauthorized => (StatusCodes.Status401Unauthorized, "No autorizado"),
            _ => (StatusCodes.Status400BadRequest, "Datos no válidos"),
        };
        var problem = new ProblemDetails { Status = status, Title = title, Detail = error.Message, Type = $"https://httpstatuses.io/{status}" };
        problem.Extensions["code"] = error.Code;
        if (error.Details is not null) problem.Extensions["errors"] = error.Details;
        return TypedResults.Problem(problem);
    }

    /// <summary>Ejecuta un caso de uso resuelto desde DI.</summary>
    public static async Task<IResult> Run<TRequest, TResponse>(this IHandler<TRequest, TResponse> handler, TRequest request,
        CancellationToken ct) => (await handler.Handle(request, ct)).ToHttp();
}

public static class SpanishProblemTitles
{
    public static string For(int status) => status switch
    {
        400 => "Datos no válidos",
        401 => "No autorizado",
        403 => "Acceso denegado",
        404 => "No encontrado",
        405 => "Método no permitido",
        409 => "Conflicto",
        429 => "Demasiadas solicitudes",
        500 => "Error interno",
        _ => "Error",
    };

    public static string Detail(int status) => status switch
    {
        401 => "Ingresa para continuar.",
        403 => "No tienes acceso a esta sección.",
        404 => "El recurso solicitado no existe.",
        429 => "Hiciste demasiados intentos. Espera un momento e inténtalo de nuevo.",
        500 => "Ocurrió un error inesperado. Intenta de nuevo en unos minutos.",
        _ => "No se pudo completar la solicitud.",
    };
}
