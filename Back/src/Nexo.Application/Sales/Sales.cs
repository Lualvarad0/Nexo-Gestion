using Nexo.Domain.Customers;
using System.Globalization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Inventory;
using Nexo.Application.Orders;
using Nexo.Application.Purchasing;
using Nexo.Domain.Common;
using Nexo.Domain.Inventory;
using Nexo.Domain.Orders;
using Nexo.Domain.Sales;

namespace Nexo.Application.Sales;

public sealed record SaleLineDto(Guid ProductId, string Code, string Name, int Quantity, decimal UnitPrice, decimal Subtotal, IReadOnlyList<string> Serials);

public sealed record SalePaymentDto(decimal Amount, string Method, DateTimeOffset At, string By, string Kind);

public sealed record SaleNoticeDto(DateTimeOffset At, string By, string Channel, string To, string Note);

/// <summary>Estado de cobro: Paid (pagado), Pending (saldo pendiente) u Overdue (vencido).</summary>
public sealed record SaleDto(
    Guid Id, string Invoice, DateTimeOffset SoldAt, Guid CustomerId, string Customer, string CustomerIdNumber, string Relationship,
    Guid LocationId, string Location, string PaymentMethod, string SoldBy, decimal Total, decimal Paid, decimal Balance, DateOnly DueOn,
    string PaymentStatus, string Delivery, DateOnly? PickupOn, DateTimeOffset? DeliveredAt, string? ReceivedBy, string? CustomerOrder,
    IReadOnlyList<SaleLineDto> Lines, IReadOnlyList<SalePaymentDto> Payments);

public sealed record ListSalesQuery(Guid? CustomerId, Guid? LocationId, string? PaymentMethod, string? Relationship, DateOnly? From);

public sealed record GetSaleQuery(Guid Id);

public sealed record SalesMonth(int Year, int Month, decimal Sales, decimal Collected);

public sealed record PickupItem(
    Guid SaleId, string Invoice, Guid CustomerId, string Customer, string? CustomerEmail, string What, DateOnly ReadyOn, int Days,
    DateOnly NextReminder, DateOnly? PickupOn, string? Response, string Seller, IReadOnlyList<SaleNoticeDto> Notices);

public sealed record DeliveredItem(Guid SaleId, string Invoice, string Customer, DateTimeOffset DeliveredAt, string Location, string? ReceivedBy);

public sealed record SalesSummary(
    decimal MonthTotal, int MonthCount, decimal PreviousMonthTotal, decimal CollectedThisMonth, decimal Balance, decimal Overdue,
    IReadOnlyList<PickupItem> Pickups, IReadOnlyList<NamedAmount> ByPaymentMethod, IReadOnlyList<NamedAmount> ByBranch,
    IReadOnlyList<SalesMonth> ByMonth, IReadOnlyList<SaleDto> Latest);

public sealed record SalesSummaryQuery(Guid? BranchId, string? PaymentMethod, Guid? SellerId);

public sealed record PaymentRow(Guid SaleId, string Invoice, string Customer, DateTimeOffset At, decimal Amount, string Method, string Kind, string By);

public sealed record Collections(decimal CollectedThisMonth, decimal Balance, decimal Overdue, IReadOnlyList<SaleDto> Debts, IReadOnlyList<PaymentRow> Payments);

public sealed record CollectionsQuery;

public sealed record Pickups(IReadOnlyList<PickupItem> Pending, IReadOnlyList<DeliveredItem> Delivered, int FirstReminderDays, int EveryDays);

public sealed record PickupsQuery;

public sealed record SaleProduct(Guid Id, string Code, string Name, bool TracksSerial, decimal CashPrice, decimal CardPrice, decimal Available,
    IReadOnlyDictionary<Guid, decimal> StockByLocation);

public sealed record SaleCustomer(Guid Id, string Name, string IdNumber, string Relationship, decimal Balance);

public sealed record OrderForSale(Guid Id, string Code, Guid CustomerId, string Status, decimal Total, decimal Paid,
    IReadOnlyList<OrderLineDto> Lines);

public sealed record SaleOptions(
    IReadOnlyList<LocationRef> Locations, IReadOnlyList<SaleProduct> Products, IReadOnlyList<SaleCustomer> Customers,
    IReadOnlyList<OrderForSale> Orders, decimal CardSurchargePercent, string NextInvoice, Nexo.Domain.Platform.Pricing Pricing, IReadOnlyList<string> PaymentMethods);

public sealed record SaleOptionsQuery;

public sealed record SaleLineInput(Guid ProductId, int Quantity, IReadOnlyList<string>? Serials);

/// <summary>
/// Registra la venta y su factura. Con <see cref="CustomerOrderId"/> se factura un pedido: se usan sus líneas y precios, su
/// reserva se convierte en salida y sus abonos pasan a la factura.
/// </summary>
public sealed record CreateSaleCommand(
    Guid CustomerId, Guid LocationId, string PaymentMethod, IReadOnlyList<SaleLineInput> Lines, decimal? AmountPaid, string? PaidWith,
    bool PendingPickup, DateOnly? PickupOn, Guid? CustomerOrderId, bool FinalConsumer = false);

public sealed record SaleCreated(Guid Id, string Invoice, decimal Total, decimal Balance);

public sealed record AddSalePaymentCommand(decimal Amount, string Method)
{
    public Guid SaleId { get; init; }
}

public sealed record SendPickupReminderCommand(bool NotifyCustomer, bool NotifyStaff)
{
    public Guid SaleId { get; init; }
}

public sealed record RecordPickupResponseCommand(string Channel, string? Response, DateOnly? PickupOn)
{
    public Guid SaleId { get; init; }
}

public sealed record RegisterSaleDeliveryCommand(string ReceivedBy, string ReceivedById)
{
    public Guid SaleId { get; init; }
}

/// <summary>Recordatorios de retiro: primer aviso a los 2 días de estar listo y luego cada 3 días (configurable más adelante).</summary>
public static class PickupReminders
{
    public const int FirstAfterDays = 2;
    public const int EveryDays = 3;

    public static DateOnly Next(DateOnly readyOn, DateOnly today)
    {
        var next = readyOn.AddDays(FirstAfterDays);
        while (next < today) next = next.AddDays(EveryDays);
        return next;
    }
}

internal static class SaleShared
{
    private static readonly TimeSpan Ecuador = TimeSpan.FromHours(-5);

    public static Error NotFound => Error.NotFound("sale.not_found", "No encontramos la venta.");

    public static IQueryable<Sale> WithDetails(this IQueryable<Sale> q) =>
        q.Include(s => s.Lines).Include(s => s.Payments).Include(s => s.Notices);

    public static Task<Sale?> LoadAsync(IAppDbContext db, Guid id, CancellationToken ct) =>
        db.Sales.WithDetails().FirstOrDefaultAsync(s => s.Id == id, ct);

    public static DateOnly LocalDay(DateTimeOffset at) => DateOnly.FromDateTime(at.ToOffset(Ecuador).DateTime);

    public static DateOnly Today(TimeProvider clock) => LocalDay(clock.GetUtcNow());

    public static DateTimeOffset MonthStart(int year, int month) => new DateTimeOffset(year, month, 1, 0, 0, 0, Ecuador).ToUniversalTime();

    public static string PaymentStatus(Sale s, DateOnly today) => s.Balance <= 0 ? "Paid" : s.IsOverdue(today) ? "Overdue" : "Pending";

    public static string Kind(SalePayment p) => p.Settles ? "Pago completo" : "Abono";

    public static async Task<IReadOnlyList<SaleDto>> ToDtosAsync(IAppDbContext db, IUserDirectory users, IReadOnlyList<Sale> sales,
        DateOnly today, CancellationToken ct)
    {
        var productIds = sales.SelectMany(s => s.Lines.Select(l => l.ProductId)).Distinct().ToList();
        var products = await db.Products.IgnoreQueryFilters(["SoftDelete"]).Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => new { p.Code, p.Name }, ct);
        var customerIds = sales.Select(s => s.CustomerId).Distinct().ToList();
        var customers = await db.Customers.IgnoreQueryFilters(["SoftDelete"]).Where(c => customerIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => new { c.Name, c.IdNumber, c.Relationship }, ct);
        var locations = await db.Locations.ToDictionaryAsync(l => l.Id, l => l.Name, ct);
        var orderIds = sales.Where(s => s.CustomerOrderId is not null).Select(s => s.CustomerOrderId!.Value).ToList();
        var orders = await db.CustomerOrders.Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Code, ct);
        var people = await users.GetAsync(sales.Select(s => s.SoldByUserId).Concat(sales.SelectMany(s => s.Payments.Select(p => p.ByUserId))), ct);
        string Person(Guid id) => people.TryGetValue(id, out var u) ? u.FullName : "Usuario";

        return [.. sales.Select(s =>
        {
            var customer = customers.GetValueOrDefault(s.CustomerId);
            return new SaleDto(s.Id, s.Invoice, s.SoldAt, s.CustomerId, customer?.Name ?? "Cliente", customer?.IdNumber ?? "", customer?.Relationship ?? "",
                s.LocationId, locations.GetValueOrDefault(s.LocationId, "Ubicación"), s.PaymentMethod, Person(s.SoldByUserId), s.Total, s.Paid, s.Balance,
                s.DueOn, PaymentStatus(s, today), s.Delivery.ToString(), s.PickupOn, s.DeliveredAt, s.ReceivedBy,
                s.CustomerOrderId is { } o ? orders.GetValueOrDefault(o) : null,
                [.. s.Lines.Select(l => new SaleLineDto(l.ProductId, products.GetValueOrDefault(l.ProductId)?.Code ?? "",
                    products.GetValueOrDefault(l.ProductId)?.Name ?? "Producto", l.Quantity, l.UnitPrice, l.Subtotal, l.Serials))],
                [.. s.Payments.OrderBy(p => p.At).Select(p => new SalePaymentDto(p.Amount, p.Method, p.At, Person(p.ByUserId), Kind(p)))]);
        })];
    }

    public static async Task<IReadOnlyList<PickupItem>> PickupsAsync(IAppDbContext db, IUserDirectory users, IReadOnlyList<Sale> pending,
        DateOnly today, CancellationToken ct)
    {
        var productIds = pending.SelectMany(s => s.Lines.Select(l => l.ProductId)).Distinct().ToList();
        var products = await db.Products.IgnoreQueryFilters(["SoftDelete"]).Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var customerIds = pending.Select(s => s.CustomerId).Distinct().ToList();
        var customers = await db.Customers.IgnoreQueryFilters(["SoftDelete"]).Where(c => customerIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => new { c.Name, c.Email }, ct);
        var people = await users.GetAsync(pending.Select(s => s.SoldByUserId).Concat(pending.SelectMany(s => s.Notices.Select(n => n.ByUserId))), ct);
        string Person(Guid id) => people.TryGetValue(id, out var u) ? u.FullName : "Usuario";

        return [.. pending.Select(s =>
        {
            var ready = LocalDay(s.SoldAt);
            var customer = customers.GetValueOrDefault(s.CustomerId);
            return new PickupItem(s.Id, s.Invoice, s.CustomerId, customer?.Name ?? "Cliente", customer?.Email,
                string.Join(", ", s.Lines.Select(l => $"{l.Quantity} × {products.GetValueOrDefault(l.ProductId, "Producto")}")),
                ready, today.DayNumber - ready.DayNumber, PickupReminders.Next(ready, today), s.PickupOn, s.CustomerResponse, Person(s.SoldByUserId),
                [.. s.Notices.OrderBy(n => n.At).Select(n => new SaleNoticeDto(n.At, Person(n.ByUserId), n.Channel, n.To, n.Note))]);
        }).OrderByDescending(p => p.Days)];
    }

    /// <summary>Serie de la próxima factura: la de la última venta (establecimiento y punto de emisión) con el siguiente secuencial.</summary>
    public static async Task<(string Establishment, string EmissionPoint, int Sequence)> NextInvoiceAsync(IAppDbContext db, CancellationToken ct)
    {
        var last = await db.Sales.OrderByDescending(s => s.SoldAt).Select(s => new { s.Establishment, s.EmissionPoint }).FirstOrDefaultAsync(ct);
        var (est, point) = last is null ? ("001", "001") : (last.Establishment, last.EmissionPoint);
        var max = await db.Sales.Where(s => s.Establishment == est && s.EmissionPoint == point).MaxAsync(s => (int?)s.Sequence, ct) ?? 0;
        return (est, point, max + 1);
    }

    public static string Invoice(string establishment, string point, int sequence) => $"{establishment}-{point}-{sequence:D9}";
}

internal sealed class ListSalesHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, TimeProvider clock)
    : IHandler<ListSalesQuery, IReadOnlyList<SaleDto>>
{
    public async Task<Result<IReadOnlyList<SaleDto>>> Handle(ListSalesQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var query = db.Sales.AsNoTracking().WithDetails().AsQueryable();
        if (q.CustomerId is { } customer) query = query.Where(s => s.CustomerId == customer);
        if (q.LocationId is { } location) query = query.Where(s => s.LocationId == location);
        if (!string.IsNullOrWhiteSpace(q.PaymentMethod)) query = query.Where(s => s.PaymentMethod.StartsWith(q.PaymentMethod));
        if (!string.IsNullOrWhiteSpace(q.Relationship))
            query = query.Where(s => db.Customers.Any(c => c.Id == s.CustomerId && c.Relationship == q.Relationship));
        if (q.From is { } from)
        {
            var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-5)).ToUniversalTime();
            query = query.Where(s => s.SoldAt >= start);
        }
        var sales = await query.OrderByDescending(s => s.SoldAt).Take(500).ToListAsync(ct);
        return Result.Success(await SaleShared.ToDtosAsync(db, users, sales, SaleShared.Today(clock), ct));
    }
}

internal sealed class GetSaleHandler(IAppDbContext db, IUserDirectory users, TimeProvider clock) : IHandler<GetSaleQuery, SaleDto>
{
    public async Task<Result<SaleDto>> Handle(GetSaleQuery q, CancellationToken ct)
    {
        var sale = await db.Sales.AsNoTracking().WithDetails().FirstOrDefaultAsync(s => s.Id == q.Id, ct);
        if (sale is null) return SaleShared.NotFound;
        return (await SaleShared.ToDtosAsync(db, users, [sale], SaleShared.Today(clock), ct))[0];
    }
}

internal sealed class SalesSummaryHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, TimeProvider clock)
    : IHandler<SalesSummaryQuery, SalesSummary>
{
    public async Task<Result<SalesSummary>> Handle(SalesSummaryQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var today = SaleShared.Today(clock);
        var query = db.Sales.AsNoTracking().WithDetails().AsQueryable();
        if (q.BranchId is { } branch) query = query.Where(s => db.Locations.Any(l => l.Id == s.LocationId && l.BranchId == branch));
        if (!string.IsNullOrWhiteSpace(q.PaymentMethod)) query = query.Where(s => s.PaymentMethod.StartsWith(q.PaymentMethod));
        if (q.SellerId is { } seller) query = query.Where(s => s.SoldByUserId == seller);
        var sales = await query.OrderByDescending(s => s.SoldAt).ToListAsync(ct);

        var monthStart = SaleShared.MonthStart(today.Year, today.Month);
        var previousStart = SaleShared.MonthStart(today.AddMonths(-1).Year, today.AddMonths(-1).Month);
        var month = sales.Where(s => s.SoldAt >= monthStart).ToList();
        var payments = sales.SelectMany(s => s.Payments).ToList();

        var branches = await db.Branches.ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var locationBranch = await db.Locations.ToDictionaryAsync(l => l.Id, l => l.BranchId, ct);
        var byMonth = Enumerable.Range(0, 6).Select(i => today.AddMonths(i - 5)).Select(d =>
        {
            var from = SaleShared.MonthStart(d.Year, d.Month);
            var to = SaleShared.MonthStart(d.AddMonths(1).Year, d.AddMonths(1).Month);
            return new SalesMonth(d.Year, d.Month, sales.Where(s => s.SoldAt >= from && s.SoldAt < to).Sum(s => s.Total),
                payments.Where(p => p.At >= from && p.At < to).Sum(p => p.Amount));
        }).ToList();

        var pending = sales.Where(s => s.Delivery == SaleDelivery.PendingPickup).ToList();
        return new SalesSummary(
            month.Sum(s => s.Total), month.Count, sales.Where(s => s.SoldAt >= previousStart && s.SoldAt < monthStart).Sum(s => s.Total),
            payments.Where(p => p.At >= monthStart).Sum(p => p.Amount), sales.Sum(s => s.Balance), sales.Where(s => s.IsOverdue(today)).Sum(s => s.Balance),
            await SaleShared.PickupsAsync(db, users, pending, today, ct),
            [.. sales.GroupBy(s => Group(s.PaymentMethod)).Select(g => new NamedAmount(g.Key, g.Sum(s => s.Total))).OrderByDescending(x => x.Value)],
            [.. sales.GroupBy(s => locationBranch.GetValueOrDefault(s.LocationId)).Select(g => new NamedAmount(branches.GetValueOrDefault(g.Key, "Sucursal"), g.Sum(s => s.Total)))
                .OrderByDescending(x => x.Value)],
            byMonth,
            await SaleShared.ToDtosAsync(db, users, [.. sales.Take(5)], today, ct));
    }

    private static string Group(string method) => method.StartsWith("Crédito", StringComparison.OrdinalIgnoreCase) ? "Crédito" : method;
}

internal sealed class CollectionsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, TimeProvider clock)
    : IHandler<CollectionsQuery, Collections>
{
    public async Task<Result<Collections>> Handle(CollectionsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var today = SaleShared.Today(clock);
        var sales = await db.Sales.AsNoTracking().WithDetails().OrderBy(s => s.DueOn).ToListAsync(ct);
        var debts = sales.Where(s => s.Balance > 0).ToList();
        var monthStart = SaleShared.MonthStart(today.Year, today.Month);
        var payments = sales.SelectMany(s => s.Payments.Select(p => (Sale: s, Payment: p))).OrderByDescending(x => x.Payment.At).Take(100).ToList();
        var customerIds = payments.Select(x => x.Sale.CustomerId).Distinct().ToList();
        var customers = await db.Customers.IgnoreQueryFilters(["SoftDelete"]).Where(c => customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var people = await users.GetAsync(payments.Select(x => x.Payment.ByUserId), ct);
        return new Collections(
            sales.SelectMany(s => s.Payments).Where(p => p.At >= monthStart).Sum(p => p.Amount),
            debts.Sum(s => s.Balance), debts.Where(s => s.IsOverdue(today)).Sum(s => s.Balance),
            await SaleShared.ToDtosAsync(db, users, debts, today, ct),
            [.. payments.Select(x => new PaymentRow(x.Sale.Id, x.Sale.Invoice, customers.GetValueOrDefault(x.Sale.CustomerId, "Cliente"), x.Payment.At,
                x.Payment.Amount, x.Payment.Method, SaleShared.Kind(x.Payment), people.TryGetValue(x.Payment.ByUserId, out var u) ? u.FullName : "Usuario"))]);
    }
}

internal sealed class PickupsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, TimeProvider clock) : IHandler<PickupsQuery, Pickups>
{
    public async Task<Result<Pickups>> Handle(PickupsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var today = SaleShared.Today(clock);
        var pending = await db.Sales.AsNoTracking().WithDetails().Where(s => s.Delivery == SaleDelivery.PendingPickup).ToListAsync(ct);
        var delivered = await db.Sales.AsNoTracking().Where(s => s.Delivery == SaleDelivery.Delivered && s.DeliveredAt != null)
            .OrderByDescending(s => s.DeliveredAt).Take(10).ToListAsync(ct);
        var customerIds = delivered.Select(s => s.CustomerId).Distinct().ToList();
        var customers = await db.Customers.IgnoreQueryFilters(["SoftDelete"]).Where(c => customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var locations = await db.Locations.ToDictionaryAsync(l => l.Id, l => l.Name, ct);
        return new Pickups(await SaleShared.PickupsAsync(db, users, pending, today, ct),
            [.. delivered.Select(s => new DeliveredItem(s.Id, s.Invoice, customers.GetValueOrDefault(s.CustomerId, "Cliente"), s.DeliveredAt!.Value,
                locations.GetValueOrDefault(s.LocationId, "Ubicación"), s.ReceivedBy))],
            PickupReminders.FirstAfterDays, PickupReminders.EveryDays);
    }
}

internal sealed class SaleOptionsHandler(IAppDbContext db, ITenantContext tenant) : IHandler<SaleOptionsQuery, SaleOptions>
{
    public async Task<Result<SaleOptions>> Handle(SaleOptionsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        var company = await db.Companies.SingleAsync(c => c.Id == companyId, ct);
        var prefs = company.ReadTechnicalPreferences();
        var surcharge = company.CardSurchargePercent;
        var locations = await db.Locations.Where(l => l.IsActive)
            .Join(db.Branches, l => l.BranchId, b => b.Id, (l, b) => new { l, b })
            .OrderBy(x => x.l.Type).ThenBy(x => x.b.Name).ThenBy(x => x.l.Name)
            .Select(x => new LocationRef(x.l.Id, x.l.Name, x.b.Id, x.b.Name, x.l.Type)).ToListAsync(ct);
        var products = await db.Products.OrderBy(p => p.Name).ToListAsync(ct);
        var levels = await db.StockLevels.Where(s => s.Quantity > 0).Select(s => new { s.ProductId, s.LocationId, s.Quantity }).ToListAsync(ct);
        var available = await Availability.AvailableAsync(db, products.Select(p => p.Id), null, ct);

        var balances = (await db.Sales.Include(s => s.Lines).Include(s => s.Payments).ToListAsync(ct))
            .GroupBy(s => s.CustomerId).ToDictionary(g => g.Key, g => g.Sum(s => s.Balance));
        var customers = await db.Customers.OrderBy(c => c.Name).Select(c => new { c.Id, c.Name, c.IdNumber, c.Relationship }).ToListAsync(ct);

        var orders = await db.CustomerOrders.Include(o => o.Lines).Include(o => o.Payments)
            .Where(o => o.Status == CustomerOrderStatus.Confirmed || o.Status == CustomerOrderStatus.ReadyForDispatch)
            .OrderBy(o => o.Number).ToListAsync(ct);
        var byId = products.ToDictionary(p => p.Id);
        var (est, point, sequence) = await SaleShared.NextInvoiceAsync(db, ct);

        return new SaleOptions(locations,
            [.. products.Select(p => new SaleProduct(p.Id, p.Code, p.Name, p.TracksSerial, p.CashPrice, p.EffectiveCardPrice(surcharge),
                available.GetValueOrDefault(p.Id),
                levels.Where(l => l.ProductId == p.Id).ToDictionary(l => l.LocationId, l => l.Quantity)))],
            [.. customers.Select(c => new SaleCustomer(c.Id, c.Name, c.IdNumber, c.Relationship, balances.GetValueOrDefault(c.Id)))],
            [.. orders.Select(o => new OrderForSale(o.Id, o.Code, o.CustomerId, o.Status.ToString(), o.Total, o.Paid,
                [.. o.Lines.Select(l => new OrderLineDto(l.ProductId, byId.GetValueOrDefault(l.ProductId)?.Code ?? "", byId.GetValueOrDefault(l.ProductId)?.Name ?? "Producto",
                    l.Quantity, l.UnitPrice, l.Reserved))]))],
            surcharge, SaleShared.Invoice(est, point, sequence), prefs.PricePolicy(true), prefs.EffectiveSalesMethods());
    }
}

internal sealed class CreateSaleValidator : AbstractValidator<CreateSaleCommand>
{
    public CreateSaleValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty().WithMessage("Elige el cliente.");
        RuleFor(x => x.LocationId).NotEmpty().WithMessage("Elige la ubicación de venta.");
        RuleFor(x => x.PaymentMethod).NotEmpty().WithMessage("Elige la forma de pago.").MaximumLength(40);
        RuleFor(x => x.Lines).NotEmpty().When(x => x.CustomerOrderId is null).WithMessage("Agrega al menos un producto.");
        RuleForEach(x => x.Lines).ChildRules(l => l.RuleFor(x => x.Quantity).GreaterThan(0).WithMessage("La cantidad debe ser mayor que cero."));
        RuleFor(x => x.AmountPaid).GreaterThanOrEqualTo(0).When(x => x.AmountPaid is not null).WithMessage("El pago no puede ser negativo.");
    }
}

internal sealed class CreateSaleHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, TimeProvider clock, StockLedger ledger)
    : IHandler<CreateSaleCommand, SaleCreated>
{
    public async Task<Result<SaleCreated>> Handle(CreateSaleCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        if (c.PendingPickup && DateRules.Check(DateField.Promise, c.PickupOn, clock) is { } dateError) return dateError;
        var customer = await db.Customers.FirstOrDefaultAsync(x => x.Id == c.CustomerId, ct);
        if (customer is null) return Error.NotFound("customer.not_found", "No encontramos el cliente.");
        var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == c.LocationId && l.IsActive, ct);
        if (location is null) return Error.NotFound("location.not_found", "La ubicación de venta no existe o está inactiva.");

        CustomerOrder? order = null;
        if (c.CustomerOrderId is { } orderId)
        {
            order = await OrderShared.LoadAsync(db, orderId, ct);
            if (order is null) return OrderShared.NotFound;
            if (!order.IsOpen) return Error.Conflict("order.closed", "El pedido ya está cerrado.");
            if (order.CustomerId != c.CustomerId) return Error.Validation("sale.order_customer", "El pedido es de otro cliente.");
        }

        var requested = order is null
            ? c.Lines.Select(l => (l.ProductId, l.Quantity, Serials: (IReadOnlyCollection<string>)(l.Serials ?? []), Price: (decimal?)null)).ToList()
            : [.. order.Lines.Select(l => (l.ProductId, l.Quantity,
                Serials: (IReadOnlyCollection<string>)(c.Lines.FirstOrDefault(x => x.ProductId == l.ProductId)?.Serials ?? []), Price: (decimal?)l.UnitPrice))];
        if (requested.GroupBy(l => l.ProductId).Any(g => g.Count() > 1)) return Error.Validation("sale.duplicated_product", "Un producto aparece dos veces.");

        var productIds = requested.Select(l => l.ProductId).ToList();
        var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        if (products.Count != productIds.Count) return Error.NotFound("product.not_found", "Uno de los productos no existe.");

        // Lo reservado para otros pedidos no se vende; la reserva del pedido que se factura sí cuenta como disponible.
        var available = await Availability.AvailableAsync(db, productIds, order?.Id, ct);
        foreach (var line in requested)
        {
            var free = available.GetValueOrDefault(line.ProductId);
            if (free < line.Quantity)
                return Error.Conflict("sale.reserved", $"Solo hay {free} unidades de {products[line.ProductId].Name} sin reservar para otros pedidos.");
        }

        var card = Sale.IsCardPayment(c.PaymentMethod);
        var company = await db.Companies.SingleAsync(x => x.Id == companyId, ct);
        var prefs = company.ReadTechnicalPreferences();
        var method = Sale.CreditDays(c.PaymentMethod) != null ? "Crédito" : card ? "Tarjeta" :
            c.PaymentMethod == "Contado" ? "Efectivo" : c.PaymentMethod;
        if (!prefs.EffectiveSalesMethods().Contains(method))
            return Error.Validation("sale.method", "La forma de pago está deshabilitada.");
        var surcharge = card ? company.CardSurchargePercent : 0m;
        var now = clock.GetUtcNow();
        var (est, point, sequence) = await SaleShared.NextInvoiceAsync(db, ct);
        var buyer = customer;
        if (c.FinalConsumer)
        {
            buyer = await db.Customers.FirstOrDefaultAsync(x => x.IdNumber == CustomerIdentification.FinalNumber, ct)
                ?? Customer.Create("Consumidor final", CustomerIdentification.FinalNumber, PersonType.Natural, null, null, null, null, null);
            if (buyer.CompanyId == Guid.Empty) db.Customers.Add(buyer);
        }
        var created = Sale.Create(companyId, est, point, sequence, buyer.Id, location.Id, c.PaymentMethod, now, SaleShared.LocalDay(now),
            user.UserId!.Value, order?.Id,
            requested.Select(l => (l.ProductId, l.Quantity,
                l.Price ?? (card ? products[l.ProductId].EffectiveCardPrice(surcharge) : products[l.ProductId].CashPrice), l.Serials)));
        if (created.IsFailure) return created.Error!;
        var sale = created.Value;
        sale.ApplyPricing(prefs.PricePolicy(true));

        foreach (var line in sale.Lines)
        {
            var removed = await ledger.RemoveAsync(products[line.ProductId], location, line.Quantity, MovementType.Sale, $"Venta a {customer.Name}",
                $"Factura {sale.Invoice}", line.Serials, ct, SerialStatus.Sold);
            if (removed.IsFailure) return removed.Error!;
        }

        if (order is not null)
        {
            if (order.Paid > 0)
            {
                var carried = sale.AddPayment(Math.Min(order.Paid, sale.Total), $"Abonos del pedido {order.Code}", now, user.UserId!.Value);
                if (carried.IsFailure) return carried.Error!;
            }
            var delivered = order.MarkDelivered(sale.Id);
            if (delivered.IsFailure) return delivered.Error!;
        }

        var credit = Sale.CreditDays(c.PaymentMethod) is not null;
        var amount = Math.Min(c.AmountPaid ?? (credit ? 0 : sale.Balance), sale.Balance);
        if (amount > 0)
        {
            var payment = c.PaidWith ?? (credit ? prefs.EffectivePaymentMethods().First() : method);
            if (payment == "Contado") payment = "Efectivo";
            if (!prefs.EffectivePaymentMethods().Contains(payment))
                return Error.Validation("sale.payment", "El medio de cobro está deshabilitado.");
            var paid = sale.AddPayment(amount, payment, now, user.UserId!.Value);
            if (paid.IsFailure) return paid.Error!;
        }
        if (c.PendingPickup) sale.LeavePendingPickup(c.PickupOn);

        db.Sales.Add(sale);
        await db.SaveChangesAsync(ct);
        return new SaleCreated(sale.Id, sale.Invoice, sale.Total, sale.Balance);
    }
}

internal sealed class AddSalePaymentValidator : AbstractValidator<AddSalePaymentCommand>
{
    public AddSalePaymentValidator()
    {
        RuleFor(x => x.Amount).GreaterThan(0).WithMessage("El pago debe ser mayor que cero.");
        RuleFor(x => x.Method).NotEmpty().WithMessage("Elige el método de pago.").MaximumLength(40);
    }
}

internal sealed class AddSalePaymentHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock) : IHandler<AddSalePaymentCommand, Done>
{
    public async Task<Result<Done>> Handle(AddSalePaymentCommand c, CancellationToken ct)
    {
        var sale = await SaleShared.LoadAsync(db, c.SaleId, ct);
        if (sale is null) return SaleShared.NotFound;
        var company = await db.Companies.SingleAsync(x => x.Id == sale.CompanyId, ct);
        if (!company.ReadTechnicalPreferences().EffectivePaymentMethods().Contains(c.Method))
            return Error.Validation("sale.payment", "El medio de cobro está deshabilitado.");
        var paid = sale.AddPayment(c.Amount, c.Method, clock.GetUtcNow(), user.UserId!.Value);
        if (paid.IsFailure) return paid.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class SendPickupReminderHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, IUserDirectory users, TimeProvider clock,
    IEmailSender email) : IHandler<SendPickupReminderCommand, Done>
{
    public async Task<Result<Done>> Handle(SendPickupReminderCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        if (!c.NotifyCustomer && !c.NotifyStaff) return Error.Validation("sale.reminder_target", "Elige a quién avisar.");
        var sale = await SaleShared.LoadAsync(db, c.SaleId, ct);
        if (sale is null) return SaleShared.NotFound;
        var customer = await db.Customers.IgnoreQueryFilters(["SoftDelete"]).FirstAsync(x => x.Id == sale.CustomerId, ct);
        if (c.NotifyCustomer && customer.Email is null)
            return Error.Validation("sale.customer_email", "El cliente no tiene correo registrado: regístralo en Clientes o avisa por teléfono.");

        var now = clock.GetUtcNow();
        var company = await db.Companies.FirstAsync(x => x.Id == companyId, ct);
        if (c.NotifyCustomer)
        {
            var added = sale.AddNotice("Correo", "Cliente", "Recordatorio de retiro", now, user.UserId!.Value);
            if (added.IsFailure) return added.Error!;
        }
        if (c.NotifyStaff)
        {
            var seller = (await users.GetAsync([sale.SoldByUserId], ct)).GetValueOrDefault(sale.SoldByUserId)?.FullName ?? "Responsable";
            var added = sale.AddNotice("Notificación", seller, "Aviso al responsable", now, user.UserId!.Value);
            if (added.IsFailure) return added.Error!;
        }
        await db.SaveChangesAsync(ct);

        if (c.NotifyCustomer)
        {
            var names = await db.Products.IgnoreQueryFilters(["SoftDelete"]).Where(p => sale.Lines.Select(l => l.ProductId).Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.Name, ct);
            var ready = SaleShared.LocalDay(sale.SoldAt).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            await email.SendAsync(new EmailMessage(customer.Email!, $"Tu compra en {company.Name} está lista para retirar",
                "Tu compra está lista para retirar",
                [$"Te recordamos que tu compra de la factura {sale.Invoice} está lista desde el {ready}.",
                 "Puedes retirarla de lunes a sábado de 09:00 a 18:00. Trae tu cédula o una autorización si viene otra persona."])
            {
                Preheader = $"Factura {sale.Invoice} · lista desde el {ready}",
                Greeting = $"Hola, {customer.ContactName ?? customer.Name}:",
                Details = [.. sale.Lines.Select(l => new EmailDetail(names.GetValueOrDefault(l.ProductId, "Producto"), $"{l.Quantity} unidad(es)")),
                    new EmailDetail("Factura", sale.Invoice)],
                Footnote = "Si ya retiraste tu compra, ignora este mensaje.",
                Brand = new EmailBrand(company.Name, company.LogoInitials, company.LogoBackground),
            }, ct);
        }
        return new Done();
    }
}

internal sealed class RecordPickupResponseValidator : AbstractValidator<RecordPickupResponseCommand>
{
    public RecordPickupResponseValidator()
    {
        RuleFor(x => x.Channel).NotEmpty().WithMessage("Elige el canal.").MaximumLength(40);
        RuleFor(x => x.Response).MaximumLength(300);
    }
}

internal sealed class RecordPickupResponseHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock) : IHandler<RecordPickupResponseCommand, Done>
{
    public async Task<Result<Done>> Handle(RecordPickupResponseCommand c, CancellationToken ct)
    {
        var sale = await SaleShared.LoadAsync(db, c.SaleId, ct);
        if (sale is null) return SaleShared.NotFound;
        if (DateRules.Check(DateField.Promise, c.PickupOn, clock, sale.PickupOn) is { } dateError) return dateError;
        var recorded = sale.RecordResponse(c.Channel, c.Response ?? "", c.PickupOn, clock.GetUtcNow(), user.UserId!.Value);
        if (recorded.IsFailure) return recorded.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class RegisterSaleDeliveryValidator : AbstractValidator<RegisterSaleDeliveryCommand>
{
    public RegisterSaleDeliveryValidator()
    {
        RuleFor(x => x.ReceivedBy).NotEmpty().WithMessage("Indica el nombre de quien retira.").MaximumLength(120);
        RuleFor(x => x.ReceivedById).NotEmpty().WithMessage("Indica la cédula de quien retira.").MaximumLength(20);
    }
}

internal sealed class RegisterSaleDeliveryHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock) : IHandler<RegisterSaleDeliveryCommand, Done>
{
    public async Task<Result<Done>> Handle(RegisterSaleDeliveryCommand c, CancellationToken ct)
    {
        var sale = await SaleShared.LoadAsync(db, c.SaleId, ct);
        if (sale is null) return SaleShared.NotFound;
        var delivered = sale.RegisterDelivery(c.ReceivedBy, c.ReceivedById, clock.GetUtcNow(), user.UserId!.Value);
        if (delivered.IsFailure) return delivered.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}
