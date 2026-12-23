using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Home;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

internal static class OwnerHomeEndpoints
{
    public static void MapOwnerHome(this WebApplication app)
    {
        var home = app.MapGroup("/api/inicio/propietario").WithTags("Inicio del propietario")
            .RequireAuthorization(NexoPolicies.OwnerOrAdministrator);
        home.MapGet("/resumen", (string? periodo, Guid? sucursalId, bool? detalle, IHandler<OwnerHomeQuery, OwnerHomeSummary> handler,
            CancellationToken ct) => handler.Run(new OwnerHomeQuery(periodo, sucursalId, detalle ?? false), ct));
        home.MapGet("/ingresos", (string? mes, Guid? sucursalId, string? periodo, IHandler<OwnerIncomeQuery, OwnerIncome> handler,
            CancellationToken ct) => handler.Run(new OwnerIncomeQuery(mes, sucursalId, periodo), ct));
        home.MapGet("/taller", (Guid? sucursalId, IHandler<OwnerWorkshopQuery, OwnerWorkshop> handler,
            CancellationToken ct) => handler.Run(new OwnerWorkshopQuery(sucursalId), ct));
        home.MapGet("/decisiones", (Guid? sucursalId, IHandler<OwnerDecisionsQuery, IReadOnlyList<OwnerDecision>> handler,
            CancellationToken ct) => handler.Run(new OwnerDecisionsQuery(sucursalId), ct));
        home.MapGet("/equipo", (Guid? sucursalId, IHandler<OwnerTeamQuery, IReadOnlyList<OwnerTeamMember>> handler,
            CancellationToken ct) => handler.Run(new OwnerTeamQuery(sucursalId), ct));
        home.MapGet("/caja", (Guid? sucursalId, IHandler<OwnerCashQuery, OwnerCash> handler, CancellationToken ct) =>
            handler.Run(new OwnerCashQuery(sucursalId), ct));
        home.MapPost("/caja/apertura", (CashEntry entry, IHandler<CashAction, Done> handler, CancellationToken ct) =>
            handler.Run(new CashAction("open", entry), ct));
        home.MapPost("/caja/gastos", (CashEntry entry, IHandler<CashAction, Done> handler, CancellationToken ct) =>
            handler.Run(new CashAction("expense", entry), ct));
        home.MapPost("/caja/arqueo", (CashEntry entry, IHandler<CashAction, Done> handler, CancellationToken ct) =>
            handler.Run(new CashAction("close", entry), ct));
        home.MapPut("/meta", (SaveOwnerGoal body, IHandler<SaveOwnerGoal, Done> handler,
            CancellationToken ct) => handler.Run(body, ct));
    }
}
