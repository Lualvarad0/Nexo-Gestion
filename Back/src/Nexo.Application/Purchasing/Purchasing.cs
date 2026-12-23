using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Inventory;
using Nexo.Domain.Common;
using Nexo.Domain.Inventory;
using Nexo.Domain.Purchasing;

namespace Nexo.Application.Purchasing;

// ---------------------------------------------------------------- Proveedores

public sealed record SupplierDto(Guid Id, string Name, string? TaxId, string? ContactName, string? Email, string? Phone, string PaymentTerms,
    int OpenOrders, decimal PurchasedThisYear);

public sealed record ListSuppliersQuery;

public sealed record SaveSupplierCommand(string Name, string? TaxId, string? ContactName, string? Email, string? Phone, string PaymentTerms)
{
    public Guid? Id { get; init; }
}

internal sealed class ListSuppliersHandler(IAppDbContext db, ITenantContext tenant, TimeProvider clock) : IHandler<ListSuppliersQuery, IReadOnlyList<SupplierDto>>
{
    public async Task<Result<IReadOnlyList<SupplierDto>>> Handle(ListSuppliersQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var year = clock.GetUtcNow().Year;
        var suppliers = await db.Suppliers.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct);
        var orders = await db.PurchaseOrders.AsNoTracking().Include(o => o.Lines).Where(o => o.Status != PurchaseOrderStatus.Cancelled).ToListAsync(ct);
        return Result.Success<IReadOnlyList<SupplierDto>>([.. suppliers.Select(s => new SupplierDto(s.Id, s.Name, s.TaxId, s.ContactName, s.Email, s.Phone,
            s.PaymentTerms, orders.Count(o => o.SupplierId == s.Id && o.Status is PurchaseOrderStatus.Draft or PurchaseOrderStatus.Sent or PurchaseOrderStatus.PartiallyReceived),
            orders.Where(o => o.SupplierId == s.Id && o.Year == year).Sum(o => o.Total)))]);
    }
}

internal sealed class SaveSupplierValidator : AbstractValidator<SaveSupplierCommand>
{
    public SaveSupplierValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Escribe la razón social.").MaximumLength(120);
        RuleFor(x => x.TaxId).Matches("^[0-9]{13}$").When(x => !string.IsNullOrWhiteSpace(x.TaxId)).WithMessage("El RUC tiene 13 dígitos.");
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email)).WithMessage("El correo no es válido.");
    }
}

internal sealed class SaveSupplierHandler(IAppDbContext db, ITenantContext tenant) : IHandler<SaveSupplierCommand, Done>
{
    public async Task<Result<Done>> Handle(SaveSupplierCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var name = c.Name.Trim();
        if (await db.Suppliers.AnyAsync(s => s.Name.ToLower() == name.ToLower() && s.Id != c.Id, ct))
            return Error.Conflict("supplier.exists", "Ya existe un proveedor con ese nombre.");
        Supplier supplier;
        if (c.Id is { } id)
        {
            var existing = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == id, ct);
            if (existing is null) return Error.NotFound("supplier.not_found", "No encontramos el proveedor.");
            supplier = existing;
        }
        else
        {
            supplier = Supplier.Create(name);
            db.Suppliers.Add(supplier);
        }
        supplier.Update(name, c.TaxId, c.ContactName, c.Email, c.Phone, c.PaymentTerms);
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

// ---------------------------------------------------------------- Órdenes de compra

public sealed record PurchaseLineDto(Guid ProductId, string Code, string Name, bool TracksSerial, int Quantity, decimal UnitCost, int Received, int Pending);

public sealed record PurchaseOrderDto(Guid Id, string Code, Guid SupplierId, string Supplier, Guid LocationId, string Location,
    DateTimeOffset CreatedAt, DateOnly? ExpectedOn, PurchaseOrderStatus Status, decimal Total, string? Notes, IReadOnlyList<PurchaseLineDto> Lines);

public sealed record ListPurchaseOrdersQuery(PurchaseOrderStatus? Status, Guid? SupplierId);

public sealed record PurchaseLineInput(Guid ProductId, int Quantity, decimal? UnitCost);

public sealed record CreatePurchaseOrderCommand(Guid SupplierId, Guid LocationId, DateOnly? ExpectedOn, string? Notes, bool Send,
    IReadOnlyList<PurchaseLineInput> Lines);

public sealed record SendPurchaseOrderCommand(Guid Id);

public sealed record CancelPurchaseOrderCommand(Guid Id);

public sealed record ReceiveLineInput(Guid ProductId, int Quantity, IReadOnlyList<string>? Serials);

public sealed record ReceivePurchaseOrderCommand(Guid LocationId, string? Document, IReadOnlyList<ReceiveLineInput> Lines)
{
    public Guid OrderId { get; init; }
}

public sealed record ReceptionDto(Guid Id, string Code, DateTimeOffset ReceivedAt, string Order, string Supplier, string Location, string By,
    string? Document, IReadOnlyList<ReceptionLineDto> Lines);

public sealed record ReceptionLineDto(string Name, int Quantity, IReadOnlyList<string> Serials);

public sealed record ListReceptionsQuery;

public sealed record PurchasingSummary(int OpenOrders, decimal PendingValue, decimal PurchasedThisMonth, int Receptions, int CustomerOrders,
    int UnitsToDeliver, IReadOnlyList<NamedAmount> ByStatus, IReadOnlyList<NamedAmount> BySupplier);

public sealed record NamedAmount(string Name, decimal Value);

public sealed record PurchasingSummaryQuery(Guid? SupplierId);

internal static class PurchaseShared
{
    public static Error NotFound => Error.NotFound("po.not_found", "No encontramos la orden de compra.");

    public static async Task<IReadOnlyList<PurchaseOrderDto>> ToDtosAsync(IAppDbContext db, IReadOnlyList<PurchaseOrder> orders, CancellationToken ct)
    {
        var productIds = orders.SelectMany(o => o.Lines.Select(l => l.ProductId)).Distinct().ToList();
        var products = await db.Products.IgnoreQueryFilters(["SoftDelete"]).Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var suppliers = await db.Suppliers.IgnoreQueryFilters(["SoftDelete"]).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var locations = await InventoryReads.LocationNamesAsync(db, ct);
        return [.. orders.Select(o => new PurchaseOrderDto(o.Id, o.Code, o.SupplierId, suppliers.GetValueOrDefault(o.SupplierId, "Proveedor"), o.LocationId,
            locations.GetValueOrDefault(o.LocationId).Name ?? "", o.CreatedAt, o.ExpectedOn, o.Status, o.Total, o.Notes,
            [.. o.Lines.Select(l => products.TryGetValue(l.ProductId, out var p)
                ? new PurchaseLineDto(l.ProductId, p.Code, p.Name, p.TracksSerial, l.Quantity, l.UnitCost, l.Received, l.Pending)
                : new PurchaseLineDto(l.ProductId, "", "Producto", false, l.Quantity, l.UnitCost, l.Received, l.Pending))]))];
    }
}

internal sealed class ListPurchaseOrdersHandler(IAppDbContext db, ITenantContext tenant) : IHandler<ListPurchaseOrdersQuery, IReadOnlyList<PurchaseOrderDto>>
{
    public async Task<Result<IReadOnlyList<PurchaseOrderDto>>> Handle(ListPurchaseOrdersQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var query = db.PurchaseOrders.AsNoTracking().Include(o => o.Lines).AsQueryable();
        if (q.Status is { } status) query = query.Where(o => o.Status == status);
        if (q.SupplierId is { } supplier) query = query.Where(o => o.SupplierId == supplier);
        var orders = await query.OrderByDescending(o => o.Year).ThenByDescending(o => o.Number).ToListAsync(ct);
        return Result.Success(await PurchaseShared.ToDtosAsync(db, orders, ct));
    }
}

internal sealed class CreatePurchaseOrderValidator : AbstractValidator<CreatePurchaseOrderCommand>
{
    public CreatePurchaseOrderValidator()
    {
        RuleFor(x => x.SupplierId).NotEmpty().WithMessage("Elige el proveedor.");
        RuleFor(x => x.LocationId).NotEmpty().WithMessage("Elige dónde se recibirá.");
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Agrega al menos un producto.");
        RuleForEach(x => x.Lines).ChildRules(l => l.RuleFor(x => x.Quantity).GreaterThan(0).WithMessage("La cantidad debe ser mayor que cero."));
    }
}

internal sealed class CreatePurchaseOrderHandler(IAppDbContext db, ITenantContext tenant, TimeProvider clock) : IHandler<CreatePurchaseOrderCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreatePurchaseOrderCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        if (DateRules.Check(DateField.Promise, c.ExpectedOn, clock) is { } dateError) return dateError;
        if (!await db.Suppliers.AnyAsync(s => s.Id == c.SupplierId, ct)) return Error.NotFound("supplier.not_found", "No encontramos el proveedor.");
        if (!await db.Locations.AnyAsync(l => l.Id == c.LocationId && l.IsActive, ct)) return Error.NotFound("location.not_found", "No encontramos la ubicación.");
        var productIds = c.Lines.Select(l => l.ProductId).ToList();
        var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        if (products.Count != productIds.Distinct().Count()) return Error.NotFound("product.not_found", "Uno de los productos no existe.");

        var now = clock.GetUtcNow();
        var year = now.ToOffset(TimeSpan.FromHours(-5)).Year;
        var number = (await db.PurchaseOrders.Where(o => o.Year == year).MaxAsync(o => (int?)o.Number, ct) ?? 0) + 1;
        var created = PurchaseOrder.Create(companyId, year, number, c.SupplierId, c.LocationId, c.ExpectedOn, c.Notes,
            c.Lines.Select(l => (l.ProductId, l.Quantity, l.UnitCost ?? products[l.ProductId].Cost)));
        if (created.IsFailure) return created.Error!;
        if (c.Send) created.Value.Send(now);
        db.PurchaseOrders.Add(created.Value);
        await db.SaveChangesAsync(ct);
        return created.Value.Id;
    }
}

internal sealed class SendPurchaseOrderHandler(IAppDbContext db, TimeProvider clock) : IHandler<SendPurchaseOrderCommand, Done>
{
    public async Task<Result<Done>> Handle(SendPurchaseOrderCommand c, CancellationToken ct)
    {
        var order = await db.PurchaseOrders.FirstOrDefaultAsync(o => o.Id == c.Id, ct);
        if (order is null) return PurchaseShared.NotFound;
        var sent = order.Send(clock.GetUtcNow());
        if (sent.IsFailure) return sent.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class CancelPurchaseOrderHandler(IAppDbContext db) : IHandler<CancelPurchaseOrderCommand, Done>
{
    public async Task<Result<Done>> Handle(CancelPurchaseOrderCommand c, CancellationToken ct)
    {
        var order = await db.PurchaseOrders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == c.Id, ct);
        if (order is null) return PurchaseShared.NotFound;
        var cancelled = order.Cancel();
        if (cancelled.IsFailure) return cancelled.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

/// <summary>Recibe mercadería de una orden: suma stock (con series) en la ubicación y deja la recepción registrada.</summary>
internal sealed class ReceivePurchaseOrderHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, TimeProvider clock, StockLedger ledger)
    : IHandler<ReceivePurchaseOrderCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ReceivePurchaseOrderCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        var order = await db.PurchaseOrders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == c.OrderId, ct);
        if (order is null) return PurchaseShared.NotFound;
        var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == c.LocationId && l.IsActive, ct);
        if (location is null) return Error.NotFound("location.not_found", "No encontramos la ubicación.");
        var lines = c.Lines.Where(l => l.Quantity > 0).ToList();
        if (lines.Count == 0) return Error.Validation("reception.empty", "Indica al menos una cantidad recibida.");

        var supplier = await db.Suppliers.Where(s => s.Id == order.SupplierId).Select(s => s.Name).FirstAsync(ct);
        var number = (await db.Receptions.MaxAsync(r => (int?)r.Number, ct) ?? 0) + 1;
        var reception = Reception.Create(companyId, number, order.Id, location.Id, clock.GetUtcNow(), user.UserId!.Value, c.Document);
        foreach (var line in lines)
        {
            var received = order.Receive(line.ProductId, line.Quantity);
            if (received.IsFailure) return received.Error!;
            var product = await db.Products.FirstAsync(p => p.Id == line.ProductId, ct);
            var orderLine = order.Lines.First(l => l.ProductId == line.ProductId);
            var added = await ledger.AddAsync(product, location, line.Quantity, MovementType.Entry, "Recepción de orden de compra",
                $"{order.Code} · {supplier}", orderLine.UnitCost, line.Serials ?? [], ct);
            if (added.IsFailure) return added.Error!;
            reception.AddLine(product.Id, line.Quantity, (line.Serials ?? []).Select(s => s.Trim().ToUpperInvariant()).Where(s => s.Length > 0));
        }
        db.Receptions.Add(reception);
        await db.SaveChangesAsync(ct);
        return reception.Id;
    }
}

internal sealed class ListReceptionsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users) : IHandler<ListReceptionsQuery, IReadOnlyList<ReceptionDto>>
{
    public async Task<Result<IReadOnlyList<ReceptionDto>>> Handle(ListReceptionsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var receptions = await db.Receptions.AsNoTracking().Include(r => r.Lines).OrderByDescending(r => r.ReceivedAt).Take(200).ToListAsync(ct);
        var orderIds = receptions.Select(r => r.PurchaseOrderId).Distinct().ToList();
        var orders = await db.PurchaseOrders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, ct);
        var suppliers = await db.Suppliers.IgnoreQueryFilters(["SoftDelete"]).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var productIds = receptions.SelectMany(r => r.Lines.Select(l => l.ProductId)).Distinct().ToList();
        var products = await db.Products.IgnoreQueryFilters(["SoftDelete"]).Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var locations = await InventoryReads.LocationNamesAsync(db, ct);
        var people = await users.GetAsync(receptions.Select(r => r.ReceivedByUserId), ct);
        return Result.Success<IReadOnlyList<ReceptionDto>>([.. receptions.Select(r =>
        {
            var order = orders.GetValueOrDefault(r.PurchaseOrderId);
            return new ReceptionDto(r.Id, r.Code, r.ReceivedAt, order?.Code ?? "", order is null ? "" : suppliers.GetValueOrDefault(order.SupplierId, ""),
                locations.GetValueOrDefault(r.LocationId).Name ?? "", people.TryGetValue(r.ReceivedByUserId, out var u) ? u.FullName : "Usuario", r.Document,
                [.. r.Lines.Select(l => new ReceptionLineDto(products.GetValueOrDefault(l.ProductId, "Producto"), l.Quantity, l.Serials))]);
        })]);
    }
}

internal sealed class PurchasingSummaryHandler(IAppDbContext db, ITenantContext tenant, TimeProvider clock) : IHandler<PurchasingSummaryQuery, PurchasingSummary>
{
    public async Task<Result<PurchasingSummary>> Handle(PurchasingSummaryQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var query = db.PurchaseOrders.AsNoTracking().Include(o => o.Lines).AsQueryable();
        if (q.SupplierId is { } supplier) query = query.Where(o => o.SupplierId == supplier);
        var orders = await query.ToListAsync(ct);
        var suppliers = await db.Suppliers.ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var now = clock.GetUtcNow().ToOffset(TimeSpan.FromHours(-5));
        var open = orders.Where(o => o.Status is PurchaseOrderStatus.Draft or PurchaseOrderStatus.Sent or PurchaseOrderStatus.PartiallyReceived).ToList();
        var customerOrders = await db.CustomerOrders.AsNoTracking().Include(o => o.Lines)
            .Where(o => o.Status == Domain.Orders.CustomerOrderStatus.Confirmed || o.Status == Domain.Orders.CustomerOrderStatus.ReadyForDispatch).ToListAsync(ct);
        return new PurchasingSummary(
            open.Count, open.Sum(o => o.Lines.Sum(l => l.Pending * l.UnitCost)),
            orders.Where(o => o.Status != PurchaseOrderStatus.Cancelled && o.CreatedAt.ToOffset(TimeSpan.FromHours(-5)) is var at && at.Year == now.Year && at.Month == now.Month).Sum(o => o.Total),
            await db.Receptions.CountAsync(ct), customerOrders.Count, customerOrders.Sum(o => o.Lines.Sum(l => l.Quantity)),
            [.. orders.GroupBy(o => o.Status).Select(g => new NamedAmount(g.Key.ToString(), g.Count()))],
            [.. orders.Where(o => o.Status != PurchaseOrderStatus.Cancelled).GroupBy(o => o.SupplierId)
                .Select(g => new NamedAmount(suppliers.GetValueOrDefault(g.Key, "Proveedor"), g.Sum(o => o.Total))).OrderByDescending(x => x.Value)]);
    }
}
