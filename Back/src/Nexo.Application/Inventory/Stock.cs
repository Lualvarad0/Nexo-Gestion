using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Catalog;
using Nexo.Domain.Common;
using Nexo.Domain.Inventory;
using Nexo.Domain.Platform;

namespace Nexo.Application.Inventory;

// ---------------------------------------------------------------- Consultas

public sealed record ProductRef(Guid Id, string Code, string Name, string Category, bool TracksSerial, decimal Cost, decimal MinStock, decimal CashPrice);

public sealed record LocationRef(Guid Id, string Name, Guid BranchId, string BranchName, LocationType Type);

public sealed record InventoryOptions(IReadOnlyList<ProductRef> Products, IReadOnlyList<LocationRef> Locations, IReadOnlyList<PersonOption> People);

public sealed record PersonOption(Guid Id, string Name);

public sealed record InventoryOptionsQuery;

public sealed record StockRow(
    Guid ProductId, string Code, string Name, string Category, string Supplier, Guid LocationId, string LocationName, string BranchName,
    decimal Quantity, decimal MinStock, bool TracksSerial, int Serials, string Status);

public sealed record ListStockQuery(string? Search, Guid? BranchId, Guid? LocationId, string? Category, string? Status);

public sealed record MonthFlow(int Year, int Month, decimal Entries, decimal Outflows);

public sealed record NamedCount(string Name, decimal Value);

public sealed record ProductOutflow(Guid ProductId, string Code, string Name, decimal Outflow, decimal PreviousOutflow, decimal Stock, decimal MinStock,
    int CoverageDays, string Status);

public sealed record StockSummary(
    decimal Units, decimal Value, int ProductCount, int LocationCount, int LowCount, decimal MonthOutflow,
    IReadOnlyList<ProductOutflow> TopOutflows, IReadOnlyList<ProductOutflow> ToReplenish, IReadOnlyList<NamedCount> UnitsByLocation,
    IReadOnlyList<MonthFlow> Flows);

public sealed record StockSummaryQuery(Guid? BranchId);

public sealed record OutflowsQuery(int Year, int Month);

public sealed record MovementDto(
    Guid Id, DateTimeOffset At, MovementType Type, Guid ProductId, string ProductName, decimal Quantity, string? From, string? To,
    string Reason, string? Reference, IReadOnlyList<string> Serials, string By);

public sealed record ListMovementsQuery(MovementType? Type, Guid? ProductId, Guid? LocationId, Guid? UserId, int Take = 300);

public sealed record ProductStockDetail(
    Guid Id, string Code, string Name, string Category, string Supplier, decimal Cost, decimal CashPrice, decimal CardPrice,
    bool CardPriceIsManual, bool TracksSerial, decimal MinStock, decimal Total, string Status,
    IReadOnlyList<StockRow> Locations, IReadOnlyList<string> SerialsInStock, IReadOnlyList<MovementDto> Movements) { public string? Photo { get; init; } }

public sealed record ProductStockQuery(Guid ProductId);

internal static class InventoryReads
{
    public static async Task<Dictionary<Guid, (string Name, string Branch, Guid BranchId)>> LocationNamesAsync(IAppDbContext db, CancellationToken ct) =>
        await db.Locations.IgnoreQueryFilters(["SoftDelete"])
            .Join(db.Branches.IgnoreQueryFilters(["SoftDelete"]), l => l.BranchId, b => b.Id, (l, b) => new { l.Id, l.Name, Branch = b.Name, BranchId = b.Id })
            .ToDictionaryAsync(x => x.Id, x => (x.Name, x.Branch, x.BranchId), ct);

    public static async Task<IReadOnlyList<MovementDto>> MovementsAsync(IAppDbContext db, IUserDirectory users, IQueryable<StockMovement> query,
        int take, CancellationToken ct)
    {
        var rows = await query.OrderByDescending(m => m.At).Take(take).ToListAsync(ct);
        var productIds = rows.Select(r => r.ProductId).Distinct().ToList();
        var products = await db.Products.IgnoreQueryFilters(["SoftDelete"]).Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var locations = await LocationNamesAsync(db, ct);
        var people = await users.GetAsync(rows.Where(r => r.ByUserId is not null).Select(r => r.ByUserId!.Value), ct);
        string? Loc(Guid? id) => id is { } x && locations.TryGetValue(x, out var l) ? l.Name : null;
        return [.. rows.Select(m => new MovementDto(m.Id, m.At, m.Type, m.ProductId, products.GetValueOrDefault(m.ProductId, "Producto"),
            m.Quantity, Loc(m.FromLocationId), Loc(m.ToLocationId), m.Reason, m.Reference, m.Serials,
            m.ByUserId is { } u && people.TryGetValue(u, out var p) ? p.FullName : "Sistema"))];
    }

    public static readonly MovementType[] OutflowTypes = [MovementType.Sale, MovementType.Exit, MovementType.ServiceUse];

    public static async Task<IReadOnlyList<ProductOutflow>> OutflowsAsync(IAppDbContext db, DateTimeOffset monthStart, CancellationToken ct)
    {
        var monthEnd = monthStart.AddMonths(1).ToUniversalTime();
        var previousStart = monthStart.AddMonths(-1).ToUniversalTime();
        monthStart = monthStart.ToUniversalTime();
        var flows = await db.StockMovements.Where(m => OutflowTypes.Contains(m.Type) && m.At >= previousStart && m.At < monthEnd)
            .GroupBy(m => new { m.ProductId, Current = m.At >= monthStart })
            .Select(g => new { g.Key.ProductId, g.Key.Current, Units = g.Sum(m => m.Quantity) }).ToListAsync(ct);
        var yearAgo = monthEnd.AddDays(-365);
        var yearly = await db.StockMovements.Where(m => OutflowTypes.Contains(m.Type) && m.At >= yearAgo && m.At < monthEnd)
            .GroupBy(m => m.ProductId).Select(g => new { g.Key, Units = g.Sum(m => m.Quantity) })
            .ToDictionaryAsync(x => x.Key, x => x.Units, ct);
        var stock = await db.StockLevels.GroupBy(s => s.ProductId).Select(g => new { g.Key, Units = g.Sum(s => s.Quantity) })
            .ToDictionaryAsync(x => x.Key, x => x.Units, ct);
        var products = await db.Products.AsNoTracking().ToListAsync(ct);

        return [.. products.Select(p =>
            {
                var current = flows.Where(f => f.ProductId == p.Id && f.Current).Sum(f => f.Units);
                var previous = flows.Where(f => f.ProductId == p.Id && !f.Current).Sum(f => f.Units);
                var units = stock.GetValueOrDefault(p.Id);
                var daily = Math.Max(0.1m, yearly.GetValueOrDefault(p.Id) / 365m);
                return new ProductOutflow(p.Id, p.Code, p.Name, current, previous, units, p.MinStock, (int)Math.Round(units / daily),
                    StockStatus.Of(units, p.MinStock));
            })
            .OrderByDescending(x => x.Outflow).ThenBy(x => x.Name)];
    }
}

internal sealed class InventoryOptionsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users)
    : IHandler<InventoryOptionsQuery, InventoryOptions>
{
    public async Task<Result<InventoryOptions>> Handle(InventoryOptionsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var products = await db.Products.OrderBy(p => p.Name)
            .Select(p => new ProductRef(p.Id, p.Code, p.Name, p.Category, p.TracksSerial, p.Cost, p.MinStock, p.CashPrice)).ToListAsync(ct);
        var locations = await db.Locations.Where(l => l.IsActive)
            .Join(db.Branches, l => l.BranchId, b => b.Id, (l, b) => new { l, b })
            .OrderBy(x => x.b.Name).ThenBy(x => x.l.Name)
            .Select(x => new LocationRef(x.l.Id, x.l.Name, x.b.Id, x.b.Name, x.l.Type)).ToListAsync(ct);
        var memberIds = await db.Memberships.Where(m => m.Status == Domain.Identity.MembershipStatus.Active).Select(m => m.UserId).ToListAsync(ct);
        var people = (await users.GetAsync(memberIds, ct)).Values.OrderBy(u => u.FullName).Select(u => new PersonOption(u.Id, u.FullName));
        return new InventoryOptions(products, locations, [.. people]);
    }
}

internal sealed class ListStockHandler(IAppDbContext db, ITenantContext tenant) : IHandler<ListStockQuery, IReadOnlyList<StockRow>>
{
    public async Task<Result<IReadOnlyList<StockRow>>> Handle(ListStockQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var rows = await StockRows.QueryAsync(db, q.BranchId, q.LocationId, null, ct);
        if (!string.IsNullOrWhiteSpace(q.Category)) rows = [.. rows.Where(r => r.Category == q.Category)];
        if (!string.IsNullOrWhiteSpace(q.Status)) rows = [.. rows.Where(r => r.Status == q.Status)];
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim().ToUpperInvariant();
            var bySerial = await db.SerialUnits.Where(s => s.Status == SerialStatus.InStock && s.Serial.Contains(term))
                .Select(s => s.ProductId).Distinct().ToListAsync(ct);
            rows = [.. rows.Where(r => r.Name.Contains(q.Search.Trim(), StringComparison.OrdinalIgnoreCase) ||
                                       r.Code.Contains(term, StringComparison.OrdinalIgnoreCase) || bySerial.Contains(r.ProductId))];
        }
        return Result.Success<IReadOnlyList<StockRow>>(rows);
    }
}

internal static class StockRows
{
    public static async Task<List<StockRow>> QueryAsync(IAppDbContext db, Guid? branchId, Guid? locationId, Guid? productId, CancellationToken ct)
    {
        var query = from s in db.StockLevels
                    join p in db.Products on s.ProductId equals p.Id
                    join l in db.Locations on s.LocationId equals l.Id
                    join b in db.Branches on l.BranchId equals b.Id
                    select new { s, p, l, b };
        if (branchId is { } br) query = query.Where(x => x.b.Id == br);
        if (locationId is { } loc) query = query.Where(x => x.l.Id == loc);
        if (productId is { } pid) query = query.Where(x => x.p.Id == pid);
        var rows = await query.OrderBy(x => x.p.Name).ThenBy(x => x.b.Name).ThenBy(x => x.l.Name)
            .Select(x => new { x.p.Id, x.p.Code, x.p.Name, x.p.Category, x.p.Supplier, LocationId = x.l.Id, LocationName = x.l.Name,
                BranchName = x.b.Name, x.s.Quantity, x.p.MinStock, x.p.TracksSerial })
            .ToListAsync(ct);
        var serials = await db.SerialUnits.Where(u => u.Status == SerialStatus.InStock && u.LocationId != null)
            .GroupBy(u => new { u.ProductId, u.LocationId }).Select(g => new { g.Key.ProductId, g.Key.LocationId, Count = g.Count() })
            .ToListAsync(ct);
        return [.. rows.Select(r => new StockRow(r.Id, r.Code, r.Name, r.Category, r.Supplier, r.LocationId, r.LocationName, r.BranchName,
            r.Quantity, r.MinStock, r.TracksSerial,
            serials.FirstOrDefault(s => s.ProductId == r.Id && s.LocationId == r.LocationId)?.Count ?? 0,
            StockStatus.Of(r.Quantity, r.MinStock)))];
    }
}

internal sealed class StockSummaryHandler(IAppDbContext db, ITenantContext tenant, TimeProvider clock) : IHandler<StockSummaryQuery, StockSummary>
{
    public async Task<Result<StockSummary>> Handle(StockSummaryQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var rows = await StockRows.QueryAsync(db, q.BranchId, null, null, ct);
        var products = await db.Products.AsNoTracking().ToListAsync(ct);
        var totals = rows.GroupBy(r => r.ProductId).ToDictionary(g => g.Key, g => g.Sum(r => r.Quantity));
        var value = products.Sum(p => p.Cost * totals.GetValueOrDefault(p.Id));

        var now = clock.GetUtcNow().ToOffset(TimeSpan.FromHours(-5));
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.FromHours(-5));
        var outflows = await InventoryReads.OutflowsAsync(db, monthStart, ct);

        var flowStart = monthStart.AddMonths(-5).ToUniversalTime();
        var moves = await db.StockMovements.Where(m => m.At >= flowStart)
            .Select(m => new { m.At, m.Type, m.Quantity }).ToListAsync(ct);
        var flows = Enumerable.Range(0, 6).Select(i => monthStart.AddMonths(i - 5)).Select(start =>
        {
            var inMonth = moves.Where(m => m.At >= start && m.At < start.AddMonths(1)).ToList();
            return new MonthFlow(start.Year, start.Month,
                inMonth.Where(m => m.Type == MovementType.Entry || (m.Type == MovementType.Adjustment && m.Quantity > 0)).Sum(m => Math.Abs(m.Quantity)),
                inMonth.Where(m => InventoryReads.OutflowTypes.Contains(m.Type) || (m.Type == MovementType.Adjustment && m.Quantity < 0))
                    .Sum(m => Math.Abs(m.Quantity)));
        }).ToList();

        var locations = await db.Locations.Where(l => l.IsActive && (q.BranchId == null || l.BranchId == q.BranchId)).OrderBy(l => l.Name).ToListAsync(ct);
        var low = outflows.Where(o => o.Stock < o.MinStock).ToList();
        return new StockSummary(
            rows.Sum(r => r.Quantity), value, products.Count, locations.Count, low.Count, outflows.Sum(o => o.Outflow),
            [.. outflows.Take(6)], low,
            [.. locations.Select(l => new NamedCount(l.Name, rows.Where(r => r.LocationId == l.Id).Sum(r => r.Quantity)))],
            flows);
    }
}

internal sealed class OutflowsHandler(IAppDbContext db, ITenantContext tenant) : IHandler<OutflowsQuery, IReadOnlyList<ProductOutflow>>
{
    public async Task<Result<IReadOnlyList<ProductOutflow>>> Handle(OutflowsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        if (q.Month is < 1 or > 12) return Error.Validation("period.invalid", "El mes no es válido.");
        var start = new DateTimeOffset(q.Year, q.Month, 1, 0, 0, 0, TimeSpan.FromHours(-5));
        return Result.Success(await InventoryReads.OutflowsAsync(db, start, ct));
    }
}

internal sealed class ListMovementsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users)
    : IHandler<ListMovementsQuery, IReadOnlyList<MovementDto>>
{
    public async Task<Result<IReadOnlyList<MovementDto>>> Handle(ListMovementsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var query = db.StockMovements.AsNoTracking();
        if (q.Type is { } type) query = query.Where(m => m.Type == type);
        if (q.ProductId is { } product) query = query.Where(m => m.ProductId == product);
        if (q.LocationId is { } location) query = query.Where(m => m.FromLocationId == location || m.ToLocationId == location);
        if (q.UserId is { } userId) query = query.Where(m => m.ByUserId == userId);
        return Result.Success(await InventoryReads.MovementsAsync(db, users, query, Math.Clamp(q.Take, 1, 1000), ct));
    }
}

internal sealed class ProductStockHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, IFileStore store)
    : IHandler<ProductStockQuery, ProductStockDetail>
{
    public async Task<Result<ProductStockDetail>> Handle(ProductStockQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        var p = await db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == q.ProductId, ct);
        if (p is null) return Error.NotFound("product.not_found", "No encontramos el producto.");
        var surcharge = await db.Companies.Where(c => c.Id == companyId).Select(c => c.CardSurchargePercent).FirstAsync(ct);
        var rows = await StockRows.QueryAsync(db, null, null, p.Id, ct);
        var serials = await db.SerialUnits.Where(s => s.ProductId == p.Id && s.Status == SerialStatus.InStock)
            .OrderBy(s => s.Serial).Select(s => s.Serial).ToListAsync(ct);
        var total = rows.Sum(r => r.Quantity);
        var movements = await InventoryReads.MovementsAsync(db, users, db.StockMovements.Where(m => m.ProductId == p.Id), 100, ct);
        return new ProductStockDetail(p.Id, p.Code, p.Name, p.Category, p.Supplier, p.Cost, p.CashPrice, p.EffectiveCardPrice(surcharge),
            p.CardPrice is not null, p.TracksSerial, p.MinStock, total, StockStatus.Of(total, p.MinStock), rows, serials, movements) { Photo = await store.PhotoAsync(p.Photo, p.PhotoKey, ct) };
    }
}

// ---------------------------------------------------------------- Comandos

public sealed record EntryLine(Guid ProductId, decimal Quantity, decimal? UnitCost, IReadOnlyList<string>? Serials);

public sealed record RegisterEntryCommand(Guid LocationId, string Origin, string? Document, IReadOnlyList<EntryLine> Lines);

public sealed record RegisterExitCommand(Guid ProductId, Guid LocationId, decimal Quantity, string Reason, IReadOnlyList<string>? Serials, string? Note);

public sealed record TransferCommand(Guid ProductId, Guid FromLocationId, Guid ToLocationId, decimal Quantity, IReadOnlyList<string>? Serials,
    string? Reason);

internal static class InventoryLoad
{
    public static async Task<Result<(Product Product, Location Location)>> ProductAtAsync(IAppDbContext db, Guid productId, Guid locationId,
        CancellationToken ct)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId, ct);
        if (product is null) return Error.NotFound("product.not_found", "No encontramos el producto.");
        var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == locationId, ct);
        if (location is null) return Error.NotFound("location.not_found", "No encontramos la ubicación.");
        if (!location.IsActive) return Error.Conflict("location.inactive", $"{location.Name} está inactiva.");
        return (product, location);
    }
}

internal sealed class RegisterEntryValidator : AbstractValidator<RegisterEntryCommand>
{
    public static readonly string[] Origins = ["Compra directa", "Devolución de cliente", "Ajuste positivo", "Orden de compra"];

    public RegisterEntryValidator()
    {
        RuleFor(x => x.LocationId).NotEmpty().WithMessage("Selecciona la ubicación de ingreso.");
        RuleFor(x => x.Origin).Must(o => Origins.Contains(o)).WithMessage("Selecciona el origen del ingreso.");
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Agrega al menos un producto con cantidad.");
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.Quantity).GreaterThan(0).WithMessage("La cantidad debe ser mayor que cero.");
            l.RuleFor(x => x.UnitCost).GreaterThanOrEqualTo(0).When(x => x.UnitCost is not null).WithMessage("El costo no puede ser negativo.");
        });
    }
}

internal sealed class RegisterEntryHandler(IAppDbContext db, ITenantContext tenant, StockLedger ledger) : IHandler<RegisterEntryCommand, Done>
{
    public async Task<Result<Done>> Handle(RegisterEntryCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        foreach (var line in c.Lines)
        {
            var loaded = await InventoryLoad.ProductAtAsync(db, line.ProductId, c.LocationId, ct);
            if (loaded.IsFailure) return loaded.Error!;
            var (product, location) = loaded.Value;
            var added = await ledger.AddAsync(product, location, line.Quantity, MovementType.Entry, c.Origin, c.Document, line.UnitCost,
                line.Serials ?? [], ct);
            if (added.IsFailure) return added.Error!;
        }
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class RegisterExitValidator : AbstractValidator<RegisterExitCommand>
{
    public RegisterExitValidator()
    {
        RuleFor(x => x.Quantity).GreaterThan(0).WithMessage("La cantidad debe ser mayor que cero.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Selecciona el motivo de la salida.").MaximumLength(120);
    }
}

internal sealed class RegisterExitHandler(IAppDbContext db, ITenantContext tenant, StockLedger ledger) : IHandler<RegisterExitCommand, Done>
{
    public async Task<Result<Done>> Handle(RegisterExitCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var loaded = await InventoryLoad.ProductAtAsync(db, c.ProductId, c.LocationId, ct);
        if (loaded.IsFailure) return loaded.Error!;
        var removed = await ledger.RemoveAsync(loaded.Value.Product, loaded.Value.Location, c.Quantity, MovementType.Exit, c.Reason, c.Note,
            c.Serials ?? [], ct);
        if (removed.IsFailure) return removed.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class TransferValidator : AbstractValidator<TransferCommand>
{
    public TransferValidator()
    {
        RuleFor(x => x.Quantity).GreaterThan(0).WithMessage("La cantidad debe ser mayor que cero.");
        RuleFor(x => x.ToLocationId).NotEqual(x => x.FromLocationId).WithMessage("Elige ubicaciones distintas.");
    }
}

internal sealed class TransferHandler(IAppDbContext db, ITenantContext tenant, StockLedger ledger) : IHandler<TransferCommand, Done>
{
    public async Task<Result<Done>> Handle(TransferCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var from = await InventoryLoad.ProductAtAsync(db, c.ProductId, c.FromLocationId, ct);
        if (from.IsFailure) return from.Error!;
        var to = await db.Locations.FirstOrDefaultAsync(l => l.Id == c.ToLocationId && l.IsActive, ct);
        if (to is null) return Error.NotFound("location.not_found", "No encontramos la ubicación de destino.");
        var moved = await ledger.TransferAsync(from.Value.Product, from.Value.Location, to, c.Quantity,
            string.IsNullOrWhiteSpace(c.Reason) ? "Reposición" : c.Reason, null, c.Serials ?? [], ct);
        if (moved.IsFailure) return moved.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}
