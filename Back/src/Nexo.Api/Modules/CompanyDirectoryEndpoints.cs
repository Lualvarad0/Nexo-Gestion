using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

internal static class CompanyDirectoryEndpoints
{
    public static void MapCompanyDirectory(this WebApplication app)
    {
        app.MapGet("/api/plataforma/empresas", async (string? estado, string? q, CompanyPlan? plan, string? actividad, string? orden,
            bool? incluirPruebas, int? pagina, int? tamano, IHandler<ListCompanyDirectoryQuery, PlatformCompanyDirectory> handler, CancellationToken ct) =>
        {
            CompanyStatus? status = estado switch
            {
                "activa" => CompanyStatus.Active,
                "por_activar" => CompanyStatus.Pending,
                "suspendida" => CompanyStatus.Suspended,
                "archivada" => CompanyStatus.Archived,
                _ => null,
            };
            if (!string.IsNullOrWhiteSpace(estado) && status is null)
                return Error.Validation("empresa.estado", "Selecciona un estado válido.").ToProblem();
            var sort = orden switch { "nombre" => "name", "recientes" => "recent", _ => "activity" };
            return await handler.Run(new ListCompanyDirectoryQuery(q, status, null, incluirPruebas ?? false,
                pagina ?? 0, tamano ?? 24, sort, plan, actividad, IncludeMetrics: true), ct);
        }).WithTags("Plataforma").RequireAuthorization(NexoPolicies.PlatformAdmin);

        app.MapGet("/api/plataforma/empresas/{id:guid}/resumen", (Guid id,
            IHandler<GetCompanySummary, CompanySummary> handler, CancellationToken ct) => handler.Run(new GetCompanySummary(id), ct))
            .WithTags("Plataforma").RequireAuthorization(NexoPolicies.PlatformAdmin);

        app.MapPost("/api/plataforma/empresas/avisos", (SendCompanyNotice notice,
            IHandler<SendCompanyNotice, CompanyNoticeResult> handler, CancellationToken ct) => handler.Run(notice, ct))
            .WithTags("Plataforma").RequireAuthorization(NexoPolicies.PlatformAdmin);
    }
}
