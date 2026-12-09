using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Orders;
using Nexo.Application.Purchasing;
using Nexo.Domain.Identity;
using Nexo.Domain.Purchasing;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public static class PurchasingEndpoints
{
    public static RouteGroupBuilder MapPurchasing(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/purchasing").WithTags("Compras");
        const Module m = Module.Purchases;

        g.MapGet("/summary", (Guid? supplierId, IHandler<PurchasingSummaryQuery, PurchasingSummary> h, CancellationToken ct) =>
            h.Run(new PurchasingSummaryQuery(supplierId), ct)).RequirePermission(m, PermissionAction.View);
        g.MapGet("/suppliers", (IHandler<ListSuppliersQuery, IReadOnlyList<SupplierDto>> h, CancellationToken ct) => h.Run(new ListSuppliersQuery(), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapPost("/suppliers", (SaveSupplierCommand body, IHandler<SaveSupplierCommand, Done> h, CancellationToken ct) => h.Run(body with { Id = null }, ct))
            .RequirePermission(m, PermissionAction.Create);
        g.MapPut("/suppliers/{id:guid}", (Guid id, SaveSupplierCommand body, IHandler<SaveSupplierCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { Id = id }, ct)).RequirePermission(m, PermissionAction.Edit);

        g.MapGet("/orders", (PurchaseOrderStatus? status, Guid? supplierId, IHandler<ListPurchaseOrdersQuery, IReadOnlyList<PurchaseOrderDto>> h,
            CancellationToken ct) => h.Run(new ListPurchaseOrdersQuery(status, supplierId), ct)).RequirePermission(m, PermissionAction.View);
        g.MapPost("/orders", (CreatePurchaseOrderCommand body, IHandler<CreatePurchaseOrderCommand, Guid> h, CancellationToken ct) => h.Run(body, ct))
            .RequirePermission(m, PermissionAction.Create);
        g.MapPost("/orders/{id:guid}/send", (Guid id, IHandler<SendPurchaseOrderCommand, Done> h, CancellationToken ct) =>
            h.Run(new SendPurchaseOrderCommand(id), ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/orders/{id:guid}/cancel", (Guid id, IHandler<CancelPurchaseOrderCommand, Done> h, CancellationToken ct) =>
            h.Run(new CancelPurchaseOrderCommand(id), ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/orders/{id:guid}/receptions", (Guid id, ReceivePurchaseOrderCommand body, IHandler<ReceivePurchaseOrderCommand, Guid> h,
            CancellationToken ct) => h.Run(body with { OrderId = id }, ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapGet("/receptions", (IHandler<ListReceptionsQuery, IReadOnlyList<ReceptionDto>> h, CancellationToken ct) => h.Run(new ListReceptionsQuery(), ct))
            .RequirePermission(m, PermissionAction.View);
        return api;
    }

    public static RouteGroupBuilder MapCustomerOrders(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/customer-orders").WithTags("Pedidos de clientes");
        const Module m = Module.CustomerOrders;

        g.MapGet("/", (Guid? customerId, bool? openOnly, IHandler<ListCustomerOrdersQuery, IReadOnlyList<CustomerOrderDto>> h, CancellationToken ct) =>
            h.Run(new ListCustomerOrdersQuery(customerId, openOnly ?? false), ct)).RequirePermission(m, PermissionAction.View);
        g.MapPost("/", (CreateCustomerOrderCommand body, IHandler<CreateCustomerOrderCommand, Guid> h, CancellationToken ct) => h.Run(body, ct))
            .RequirePermission(m, PermissionAction.Create);
        g.MapPost("/{id:guid}/payments", (Guid id, AddOrderPaymentCommand body, IHandler<AddOrderPaymentCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { OrderId = id }, ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/{id:guid}/reserve", (Guid id, IHandler<ReserveOrderCommand, Done> h, CancellationToken ct) => h.Run(new ReserveOrderCommand(id), ct))
            .RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/{id:guid}/ready", (Guid id, MarkOrderReadyCommand body, IHandler<MarkOrderReadyCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { OrderId = id }, ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/{id:guid}/cancel", (Guid id, IHandler<CancelCustomerOrderCommand, Done> h, CancellationToken ct) =>
            h.Run(new CancelCustomerOrderCommand(id), ct)).RequirePermission(m, PermissionAction.Edit);
        return api;
    }
}
