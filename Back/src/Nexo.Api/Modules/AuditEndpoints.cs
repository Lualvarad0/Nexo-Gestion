using Nexo.Api.Common;
using Nexo.Api.Identity;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

internal static class AuditEndpoints
{
    /// <summary>Filtros de la lista y de la exportación. Fechas en hora de Ecuador, ambas incluidas.</summary>
    private sealed record Filters(string? Texto, DateOnly? Desde, DateOnly? Hasta, string? Persona, Guid? Empresa, string? Categoria,
        bool? Sensibles, bool? OcultarAutomaticas, bool? OcultarPruebas)
    {
        public Nexo.Domain.Common.Error? Invalid(TimeProvider clock) =>
            DateRules.Check(DateField.Report, Desde, clock) ?? DateRules.Check(DateField.Report, Hasta, clock);

        public AuditFilter Read() => new(Texto is { Length: > 200 } ? Texto[..200] : Texto, Desde, Hasta, Persona, Empresa, Categoria, Sensibles ?? false, OcultarAutomaticas ?? false, OcultarPruebas ?? false);
    }

    public static void MapPlatformAudit(this WebApplication app)
    {
        var audit = app.MapGroup("/api/plataforma/auditoria").WithTags("Auditoría").RequireAuthorization(NexoPolicies.PlatformAdmin);

        audit.MapGet("", async ([AsParameters] Filters filters, string? cursor, IAuditBoard board, TimeProvider clock, CancellationToken ct) =>
            filters.Invalid(clock) is { } invalid ? invalid.ToProblem() : Respond(await board.ListAsync(filters.Read(), cursor, ct)));
        audit.MapGet("/{id:guid}", async (Guid id, IAuditBoard board, CancellationToken ct) => Respond(await board.GetAsync(id, ct)));
        audit.MapGet("/opciones", (IAuditBoard board, CancellationToken ct) => board.OptionsAsync(ct));
        audit.MapGet("/resumen", async (int? dias, IAuditBoard board, CancellationToken ct) => dias is null or 1 or 7 or 30 or 90
            ? Results.Ok(await board.SummaryAsync(dias ?? 7, ct))
            : Error("auditoria.rango", "Elige hoy, 7, 30 o 90 días."));
        audit.MapGet("/exportar", async ([AsParameters] Filters filters, IAuditBoard board, TimeProvider clock, CancellationToken ct) =>
        {
            if (filters.Invalid(clock) is { } invalid) return invalid.ToProblem();
            var file = await board.ExportAsync(filters.Read(), ct);
            return file.IsFailure ? file.Error!.ToProblem()
                : Results.File(file.Value, "text/csv; charset=utf-8", $"auditoria-{clock.GetUtcNow().ToOffset(TimeSpan.FromHours(-5)):yyyy-MM-dd-HHmm}.csv");
        }).RequireRecentPassword();
        audit.MapPost("/verificar", async (IAuditIntegrity integrity, IAuditBoard board, CancellationToken ct) =>
        {
            await integrity.VerifyAsync(ct);
            return await board.IntegrityAsync(ct);
        });
        audit.MapPost("/soporte/{id:guid}/cerrar", async (Guid id, IAuditBoard board, CancellationToken ct) =>
        {
            var closed = await board.CloseSupportAsync(id, ct);
            return closed.IsFailure ? closed.Error!.ToProblem() : Results.NoContent();
        });
    }

    private static IResult Respond<T>(Nexo.Domain.Common.Result<T> result) => result.IsFailure ? result.Error!.ToProblem() : Results.Ok(result.Value);

    private static IResult Error(string code, string message) => Nexo.Domain.Common.Error.Validation(code, message).ToProblem();
}
