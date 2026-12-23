using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Service;
using Nexo.Domain.Identity;
using Nexo.Domain.Service;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public static class ServiceBoardEndpoints
{
    public static void MapServiceBoard(this WebApplication app)
    {
        var group = app.MapGroup("/api/servicio").WithTags("Tablero de servicio")
            .RequirePermission(Module.Service, PermissionAction.View);
        group.MapGet("/tablero", async (string? q, Guid? tecnicoId, string? prioridad, Guid? sucursalId, ServiceBoard service, CancellationToken ct) =>
            (await service.Board(q, tecnicoId, prioridad, ct, sucursalId)).ToHttp());
        group.MapGet("/ordenes", async (ServiceOrderStatus? estado, string? q, Guid? tecnicoId, string? prioridad, string? orden,
            int? pagina, int? tamano, Guid? sucursalId, ServiceBoard service, CancellationToken ct) =>
            (await service.List(estado, q, tecnicoId, prioridad, orden, pagina ?? 1, tamano ?? 25, ct, sucursalId)).ToHttp());
        group.MapGet("/historial-serie", async (string? serie, ServiceBoard service, CancellationToken ct) =>
            (await service.History(serie, ct)).ToHttp());
        group.MapGet("/transiciones", () => Results.Ok(ServiceBoard.Transitions.ToDictionary(x => x.Key.ToString(), x => x.Value)));
        group.MapPost("/ordenes/{id:guid}/estado", async (Guid id, BoardMove body, ServiceBoard service, CancellationToken ct) =>
            (await service.Move(id, body, ct)).ToHttp()).RequirePermission(Module.Service, PermissionAction.Edit);
        group.MapPost("/ordenes/{id:guid}/deshacer", async (Guid id, BoardUndo body, ServiceBoard service, CancellationToken ct) =>
            (await service.Undo(id, body, ct)).ToHttp()).RequirePermission(Module.Service, PermissionAction.Edit);
        group.MapPost("/ordenes/{id:guid}/revertir", async (Guid id, ICurrentUser user, ServiceBoard service, CancellationToken ct) =>
            !user.IsSupportSession && user.Role is CompanyRole.CompanyOwner or CompanyRole.CompanyAdmin or CompanyRole.Supervisor
                ? (await service.Undo(id, new BoardUndo(Guid.Empty), ct, supervisorOverride: true)).ToHttp()
                : Results.Forbid()).RequirePermission(Module.Service, PermissionAction.Edit);
        group.MapPost("/ordenes/{id:guid}/presupuesto/respuesta", async (Guid id, BoardQuoteDecision body, ServiceBoard service, CancellationToken ct) =>
            (await service.DecideQuote(id, body, ct)).ToHttp()).RequirePermission(Module.Service, PermissionAction.Edit);
        group.MapGet("/configuracion", async (ICurrentUser user, ServiceBoard service, CancellationToken ct) =>
            IsCompanyAdmin(user) ? (await service.GetSettings(ct)).ToHttp() : Results.Forbid());
        group.MapPut("/configuracion", async (BoardSettings body, ICurrentUser user, ServiceBoard service, CancellationToken ct) =>
            IsCompanyAdmin(user) ? (await service.SaveSettings(body, ct)).ToHttp() : Results.Forbid());
    }

    private static bool IsCompanyAdmin(ICurrentUser user) => !user.IsSupportSession &&
        user.Role is CompanyRole.CompanyOwner or CompanyRole.CompanyAdmin;
}
