using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Sales;
using Nexo.Domain.Identity;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public static class SalesEndpoints
{
    public static RouteGroupBuilder MapSales(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/sales").WithTags("Ventas");
        const Module m = Module.Sales;

        g.MapGet("/", (Guid? customerId, Guid? locationId, string? paymentMethod, string? relationship, DateOnly? from,
            IHandler<ListSalesQuery, IReadOnlyList<SaleDto>> h, CancellationToken ct) =>
            h.Run(new ListSalesQuery(customerId, locationId, paymentMethod, relationship, from), ct)).RequirePermission(m, PermissionAction.View);
        g.MapGet("/summary", (Guid? branchId, string? paymentMethod, Guid? sellerId, IHandler<SalesSummaryQuery, SalesSummary> h, CancellationToken ct) =>
            h.Run(new SalesSummaryQuery(branchId, paymentMethod, sellerId), ct)).RequirePermission(m, PermissionAction.View);
        g.MapGet("/options", (IHandler<SaleOptionsQuery, SaleOptions> h, CancellationToken ct) => h.Run(new SaleOptionsQuery(), ct))
            .RequirePermission(m, PermissionAction.Create);
        g.MapGet("/collections", (IHandler<CollectionsQuery, Collections> h, CancellationToken ct) => h.Run(new CollectionsQuery(), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapGet("/pickups", (IHandler<PickupsQuery, Pickups> h, CancellationToken ct) => h.Run(new PickupsQuery(), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapGet("/{id:guid}", (Guid id, IHandler<GetSaleQuery, SaleDto> h, CancellationToken ct) => h.Run(new GetSaleQuery(id), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapPost("/", (CreateSaleCommand body, IHandler<CreateSaleCommand, SaleCreated> h, CancellationToken ct) => h.Run(body, ct))
            .RequirePermission(m, PermissionAction.Create);
        g.MapPost("/{id:guid}/payments", (Guid id, AddSalePaymentCommand body, IHandler<AddSalePaymentCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { SaleId = id }, ct)).RequirePermission(m, PermissionAction.Create);
        g.MapPost("/{id:guid}/reminders", (Guid id, SendPickupReminderCommand body, IHandler<SendPickupReminderCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { SaleId = id }, ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/{id:guid}/response", (Guid id, RecordPickupResponseCommand body, IHandler<RecordPickupResponseCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { SaleId = id }, ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/{id:guid}/delivery", (Guid id, RegisterSaleDeliveryCommand body, IHandler<RegisterSaleDeliveryCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { SaleId = id }, ct)).RequirePermission(m, PermissionAction.Edit);
        return api;
    }
}
