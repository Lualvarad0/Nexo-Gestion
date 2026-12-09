using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Inventory;
using Nexo.Domain.Identity;
using Nexo.Domain.Inventory;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public static class InventoryEndpoints
{
    public static RouteGroupBuilder MapInventory(this RouteGroupBuilder api)
    {
        api.MapGet("/lookups/inventory", (IHandler<InventoryOptionsQuery, InventoryOptions> h, CancellationToken ct) => h.Run(new InventoryOptionsQuery(), ct))
            .WithTags("Listas").RequireAuthorization(NexoPolicies.CommercialLookups);
        api.MapGet("/lookups/customers", (IHandler<CustomerLookupQuery, IReadOnlyList<CustomerRef>> h, CancellationToken ct) => h.Run(new CustomerLookupQuery(), ct))
            .WithTags("Listas").RequireAuthorization(NexoPolicies.CommercialLookups);

        var g = api.MapGroup("/inventory").WithTags("Inventario y stock");
        const Module m = Module.Inventory;

        g.MapGet("/options", (IHandler<InventoryOptionsQuery, InventoryOptions> h, CancellationToken ct) => h.Run(new InventoryOptionsQuery(), ct))
            .RequirePermission(m, PermissionAction.View);

        g.MapGet("/branches", (IHandler<ListBranchesQuery, IReadOnlyList<BranchDto>> h, CancellationToken ct) => h.Run(new ListBranchesQuery(), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapPost("/branches", (SaveBranchCommand body, IHandler<SaveBranchCommand, Done> h, CancellationToken ct) => h.Run(body with { Id = null }, ct))
            .RequirePermission(m, PermissionAction.Create);
        g.MapPut("/branches/{id:guid}", (Guid id, SaveBranchCommand body, IHandler<SaveBranchCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { Id = id }, ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/locations", (SaveLocationCommand body, IHandler<SaveLocationCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { Id = null }, ct)).RequirePermission(m, PermissionAction.Create);
        g.MapPut("/locations/{id:guid}", (Guid id, SaveLocationCommand body, IHandler<SaveLocationCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { Id = id }, ct)).RequirePermission(m, PermissionAction.Edit);

        g.MapGet("/stock/summary", (Guid? branchId, IHandler<StockSummaryQuery, StockSummary> h, CancellationToken ct) =>
            h.Run(new StockSummaryQuery(branchId), ct)).RequirePermission(m, PermissionAction.View);
        g.MapGet("/stock", (string? search, Guid? branchId, Guid? locationId, string? category, string? status,
                IHandler<ListStockQuery, IReadOnlyList<StockRow>> h, CancellationToken ct) =>
            h.Run(new ListStockQuery(search, branchId, locationId, category, status), ct)).RequirePermission(m, PermissionAction.View);
        g.MapGet("/stock/outflows", (int year, int month, IHandler<OutflowsQuery, IReadOnlyList<ProductOutflow>> h, CancellationToken ct) =>
            h.Run(new OutflowsQuery(year, month), ct)).RequirePermission(m, PermissionAction.View);
        g.MapGet("/products/{id:guid}", (Guid id, IHandler<ProductStockQuery, ProductStockDetail> h, CancellationToken ct) =>
            h.Run(new ProductStockQuery(id), ct)).RequirePermission(m, PermissionAction.View);
        g.MapGet("/movements", (MovementType? type, Guid? productId, Guid? locationId, Guid? userId,
                IHandler<ListMovementsQuery, IReadOnlyList<MovementDto>> h, CancellationToken ct) =>
            h.Run(new ListMovementsQuery(type, productId, locationId, userId), ct)).RequirePermission(m, PermissionAction.View);

        g.MapPost("/entries", (RegisterEntryCommand body, IHandler<RegisterEntryCommand, Done> h, CancellationToken ct) => h.Run(body, ct))
            .RequirePermission(m, PermissionAction.Create);
        g.MapPost("/exits", (RegisterExitCommand body, IHandler<RegisterExitCommand, Done> h, CancellationToken ct) => h.Run(body, ct))
            .RequirePermission(m, PermissionAction.Create);
        g.MapPost("/transfers", (TransferCommand body, IHandler<TransferCommand, Done> h, CancellationToken ct) => h.Run(body, ct))
            .RequirePermission(m, PermissionAction.Edit);

        g.MapGet("/counts", (IHandler<ListCountsQuery, IReadOnlyList<CountListItem>> h, CancellationToken ct) => h.Run(new ListCountsQuery(), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapGet("/counts/{id:guid}", (Guid id, IHandler<GetCountQuery, CountDetail> h, CancellationToken ct) => h.Run(new GetCountQuery(id), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapPost("/counts", (StartCountCommand body, IHandler<StartCountCommand, Guid> h, CancellationToken ct) => h.Run(body, ct))
            .RequirePermission(m, PermissionAction.Create);
        g.MapPost("/counts/{id:guid}/begin", (Guid id, IHandler<BeginScheduledCountCommand, Done> h, CancellationToken ct) =>
            h.Run(new BeginScheduledCountCommand(id), ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPut("/counts/{id:guid}/lines", (Guid id, SaveCountLinesCommand body, IHandler<SaveCountLinesCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { CountId = id }, ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/counts/{id:guid}/submit", (Guid id, IHandler<SubmitCountCommand, Done> h, CancellationToken ct) =>
            h.Run(new SubmitCountCommand(id), ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/counts/{id:guid}/cancel", (Guid id, CancelScheduledCountCommand body, IHandler<CancelScheduledCountCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { CountId = id }, ct)).RequirePermission(m, PermissionAction.Approve);
        g.MapPost("/counts/{id:guid}/approve", (Guid id, IHandler<ApproveCountCommand, Done> h, CancellationToken ct) =>
            h.Run(new ApproveCountCommand(id), ct)).RequirePermission(m, PermissionAction.Approve);
        return api;
    }
}
