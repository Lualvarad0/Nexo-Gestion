using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Orders;

namespace Nexo.Application.Orders;

public sealed record OrderLineDto(Guid ProductId, string Code, string Name, int Quantity, decimal UnitPrice, int Reserved);

public sealed record OrderPaymentDto(decimal Amount, string Method, DateTimeOffset At, string By);

public sealed record CustomerOrderDto(Guid Id, string Code, Guid CustomerId, string Customer, DateOnly RequiredOn, string Status,
    DateOnly? ScheduledDeliveryOn, decimal Total, decimal Paid, decimal Balance, int Units, int ReservedUnits, string? Notes,
    DateTimeOffset CreatedAt, IReadOnlyList<OrderLineDto> Lines, IReadOnlyList<OrderPaymentDto> Payments);

public sealed record ListCustomerOrdersQuery(Guid? CustomerId, bool OpenOnly);

public sealed record OrderLineInput(Guid ProductId, int Quantity, decimal? UnitPrice);

public sealed record CreateCustomerOrderCommand(Guid CustomerId, DateOnly RequiredOn, bool Reserve, decimal? InitialPayment, string? PaymentMethod,
    string? Notes, IReadOnlyList<OrderLineInput> Lines);

public sealed record AddOrderPaymentCommand(decimal Amount, string Method)
{
    public Guid OrderId { get; init; }
}

public sealed record MarkOrderReadyCommand(DateOnly? ScheduledOn)
{
    public Guid OrderId { get; init; }
}

public sealed record CancelCustomerOrderCommand(Guid OrderId);

public sealed record ReserveOrderCommand(Guid OrderId);

/// <summary>Stock disponible para vender o reservar: existencias menos lo reservado en pedidos abiertos.</summary>
public static class Availability
{
    public static async Task<Dictionary<Guid, int>> ReservedAsync(IAppDbContext db, IEnumerable<Guid> productIds, Guid? exceptOrderId, CancellationToken ct)
    {
        var ids = productIds.Distinct().ToList();
        var reserved = await db.CustomerOrders
            .Where(o => (o.Status == CustomerOrderStatus.Confirmed || o.Status == CustomerOrderStatus.ReadyForDispatch) && o.Id != exceptOrderId)
            .SelectMany(o => o.Lines).Where(l => ids.Contains(l.ProductId))
            .GroupBy(l => l.ProductId).Select(g => new { g.Key, Reserved = g.Sum(l => l.Reserved) }).ToListAsync(ct);
        return reserved.ToDictionary(x => x.Key, x => x.Reserved);
    }

    public static async Task<Dictionary<Guid, decimal>> AvailableAsync(IAppDbContext db, IEnumerable<Guid> productIds, Guid? exceptOrderId, CancellationToken ct)
    {
        var ids = productIds.Distinct().ToList();
        var stock = await db.StockLevels.Where(s => ids.Contains(s.ProductId)).GroupBy(s => s.ProductId)
            .Select(g => new { g.Key, Units = g.Sum(s => s.Quantity - s.Reserved) }).ToDictionaryAsync(x => x.Key, x => x.Units, ct);
        var reserved = await ReservedAsync(db, ids, exceptOrderId, ct);
        return ids.ToDictionary(id => id, id => Math.Max(0, stock.GetValueOrDefault(id) - reserved.GetValueOrDefault(id)));
    }
}

internal static class OrderShared
{
    public static Error NotFound => Error.NotFound("order.not_found", "No encontramos el pedido.");

    public static Task<CustomerOrder?> LoadAsync(IAppDbContext db, Guid id, CancellationToken ct) =>
        db.CustomerOrders.Include(o => o.Lines).Include(o => o.Payments).FirstOrDefaultAsync(o => o.Id == id, ct);

    public static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(-5)).DateTime);

    public static string Status(CustomerOrder o, DateOnly today) =>
        o.IsLate(today) ? "Late" : o.Status.ToString();

    public static async Task<IReadOnlyList<CustomerOrderDto>> ToDtosAsync(IAppDbContext db, IUserDirectory users, IReadOnlyList<CustomerOrder> orders,
        DateOnly today, CancellationToken ct)
    {
        var productIds = orders.SelectMany(o => o.Lines.Select(l => l.ProductId)).Distinct().ToList();
        var products = await db.Products.IgnoreQueryFilters(["SoftDelete"]).Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var customerIds = orders.Select(o => o.CustomerId).Distinct().ToList();
        var customers = await db.Customers.IgnoreQueryFilters(["SoftDelete"]).Where(c => customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var people = await users.GetAsync(orders.SelectMany(o => o.Payments.Select(p => p.ByUserId)), ct);
        return [.. orders.Select(o => new CustomerOrderDto(o.Id, o.Code, o.CustomerId, customers.GetValueOrDefault(o.CustomerId, "Cliente"), o.RequiredOn,
            Status(o, today), o.ScheduledDeliveryOn, o.Total, o.Paid, o.Balance, o.Lines.Sum(l => l.Quantity), o.Lines.Sum(l => l.Reserved), o.Notes,
            o.CreatedAt,
            [.. o.Lines.Select(l => new OrderLineDto(l.ProductId, products.GetValueOrDefault(l.ProductId)?.Code ?? "", products.GetValueOrDefault(l.ProductId)?.Name ?? "Producto",
                l.Quantity, l.UnitPrice, l.Reserved))],
            [.. o.Payments.OrderBy(p => p.At).Select(p => new OrderPaymentDto(p.Amount, p.Method, p.At, people.TryGetValue(p.ByUserId, out var u) ? u.FullName : "Usuario"))]))];
    }
}

internal sealed class ListCustomerOrdersHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, TimeProvider clock)
    : IHandler<ListCustomerOrdersQuery, IReadOnlyList<CustomerOrderDto>>
{
    public async Task<Result<IReadOnlyList<CustomerOrderDto>>> Handle(ListCustomerOrdersQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var query = db.CustomerOrders.AsNoTracking().Include(o => o.Lines).Include(o => o.Payments).AsQueryable();
        if (q.CustomerId is { } customer) query = query.Where(o => o.CustomerId == customer);
        if (q.OpenOnly) query = query.Where(o => o.Status == CustomerOrderStatus.Confirmed || o.Status == CustomerOrderStatus.ReadyForDispatch);
        var orders = await query.OrderByDescending(o => o.Number).ToListAsync(ct);
        return Result.Success(await OrderShared.ToDtosAsync(db, users, orders, OrderShared.Today(clock), ct));
    }
}

internal sealed class CreateCustomerOrderValidator : AbstractValidator<CreateCustomerOrderCommand>
{
    public CreateCustomerOrderValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty().WithMessage("Elige el cliente.");
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Agrega al menos un producto.");
        RuleForEach(x => x.Lines).ChildRules(l => l.RuleFor(x => x.Quantity).GreaterThan(0).WithMessage("La cantidad debe ser mayor que cero."));
        RuleFor(x => x.InitialPayment).GreaterThanOrEqualTo(0).When(x => x.InitialPayment is not null).WithMessage("El abono no puede ser negativo.");
    }
}

/// <summary>Crea el pedido reservando lo que haya disponible (sin quitarle unidades a otros pedidos).</summary>
internal sealed class CreateCustomerOrderHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, TimeProvider clock)
    : IHandler<CreateCustomerOrderCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateCustomerOrderCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        if (DateRules.Check(DateField.Promise, c.RequiredOn, clock) is { } dateError) return dateError;
        if (!await db.Customers.AnyAsync(x => x.Id == c.CustomerId, ct)) return Error.NotFound("customer.not_found", "No encontramos el cliente.");
        var productIds = c.Lines.Select(l => l.ProductId).ToList();
        var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        if (products.Count != productIds.Distinct().Count()) return Error.NotFound("product.not_found", "Uno de los productos no existe.");
        var available = c.Reserve ? await Availability.AvailableAsync(db, productIds, null, ct) : [];

        var number = (await db.CustomerOrders.MaxAsync(o => (int?)o.Number, ct) ?? 0) + 1;
        var created = CustomerOrder.Create(companyId, number, c.CustomerId, c.RequiredOn, c.Notes,
            c.Lines.Select(l => (l.ProductId, l.Quantity, l.UnitPrice ?? products[l.ProductId].CashPrice,
                c.Reserve ? Math.Min(l.Quantity, (int)Math.Floor(available.GetValueOrDefault(l.ProductId))) : 0)));
        if (created.IsFailure) return created.Error!;
        var order = created.Value;
        if (c.InitialPayment is > 0)
        {
            var paid = order.AddPayment(c.InitialPayment.Value, c.PaymentMethod ?? "Efectivo", clock.GetUtcNow(), user.UserId!.Value);
            if (paid.IsFailure) return paid.Error!;
        }
        db.CustomerOrders.Add(order);
        await db.SaveChangesAsync(ct);
        return order.Id;
    }
}

internal sealed class AddOrderPaymentValidator : AbstractValidator<AddOrderPaymentCommand>
{
    public AddOrderPaymentValidator()
    {
        RuleFor(x => x.Amount).GreaterThan(0).WithMessage("El abono debe ser mayor que cero.");
        RuleFor(x => x.Method).NotEmpty().WithMessage("Elige la forma de pago.").MaximumLength(40);
    }
}

internal sealed class AddOrderPaymentHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock) : IHandler<AddOrderPaymentCommand, Done>
{
    public async Task<Result<Done>> Handle(AddOrderPaymentCommand c, CancellationToken ct)
    {
        var order = await OrderShared.LoadAsync(db, c.OrderId, ct);
        if (order is null) return OrderShared.NotFound;
        var paid = order.AddPayment(c.Amount, c.Method, clock.GetUtcNow(), user.UserId!.Value);
        if (paid.IsFailure) return paid.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

/// <summary>Completa las reservas pendientes con el stock que haya llegado.</summary>
internal sealed class ReserveOrderHandler(IAppDbContext db) : IHandler<ReserveOrderCommand, Done>
{
    public async Task<Result<Done>> Handle(ReserveOrderCommand c, CancellationToken ct)
    {
        var order = await OrderShared.LoadAsync(db, c.OrderId, ct);
        if (order is null) return OrderShared.NotFound;
        if (!order.IsOpen) return Error.Conflict("order.closed", "El pedido ya está cerrado.");
        var available = await Availability.AvailableAsync(db, order.Lines.Select(l => l.ProductId), order.Id, ct);
        foreach (var line in order.Lines)
            order.Reserve(line.ProductId, Math.Min(line.Quantity, (int)Math.Floor(available.GetValueOrDefault(line.ProductId))) - line.Reserved);
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class MarkOrderReadyHandler(IAppDbContext db, TimeProvider clock) : IHandler<MarkOrderReadyCommand, Done>
{
    public async Task<Result<Done>> Handle(MarkOrderReadyCommand c, CancellationToken ct)
    {
        var order = await OrderShared.LoadAsync(db, c.OrderId, ct);
        if (order is null) return OrderShared.NotFound;
        if (DateRules.Check(DateField.Promise, c.ScheduledOn, clock, order.ScheduledDeliveryOn) is { } dateError) return dateError;
        var ready = order.MarkReady(c.ScheduledOn);
        if (ready.IsFailure) return ready.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class CancelCustomerOrderHandler(IAppDbContext db) : IHandler<CancelCustomerOrderCommand, Done>
{
    public async Task<Result<Done>> Handle(CancelCustomerOrderCommand c, CancellationToken ct)
    {
        var order = await OrderShared.LoadAsync(db, c.OrderId, ct);
        if (order is null) return OrderShared.NotFound;
        var cancelled = order.Cancel();
        if (cancelled.IsFailure) return cancelled.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}
