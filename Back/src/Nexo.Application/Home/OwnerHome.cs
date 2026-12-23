using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Sales;
using Nexo.Domain.Service;

namespace Nexo.Application.Home;

public sealed record OwnerHomeQuery(string? Period, Guid? BranchId, bool Details = false);
public sealed record OwnerHomeBranch(Guid Id, string Name);
public sealed record OwnerHomeDebt(Guid Id, string Reference, string Customer, decimal Balance, bool Service);
public sealed record OwnerHomeSummary(DateTimeOffset UpdatedAt, IReadOnlyList<OwnerHomeBranch> Branches,
    decimal? Income, decimal? IncomeChange, IReadOnlyList<decimal> Spark, decimal? Receivable, int DeliveredWithBalance,
    int? OpenOrders, int? ReadyOrders, int LateOrders, decimal? GrossMargin, decimal? MarginChange,
    decimal? AverageTicket, int MissingCosts, int? NewCustomers, decimal? RepeatCustomers, IReadOnlyList<OwnerHomeDebt>? Debts);

internal static class OwnerHomeData
{
    public static Error InvalidBranch => Error.Validation("inicio.sucursal", "Elige una sucursal activa de esta empresa.");

    public static Task<bool> HasBranch(IAppDbContext db, Guid company, Guid? branch, CancellationToken ct) =>
        branch is null ? Task.FromResult(true) :
            db.Branches.AnyAsync(b => b.CompanyId == company && b.Id == branch && b.IsActive, ct);

    public static DateTimeOffset Utc(DateTime local, TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeToUtc(local, zone);

    public static IQueryable<Sale> Sales(IAppDbContext db, Guid company, Guid? branch) =>
        db.Sales.Where(s => s.CompanyId == company &&
            (branch == null || db.Locations.Any(l => l.Id == s.LocationId && l.BranchId == branch)));

    public static IQueryable<ServiceOrder> Orders(IAppDbContext db, Guid company, Guid? branch) =>
        db.ServiceOrders.Where(o => o.CompanyId == company && (branch == null || o.BranchId == branch));

    public static IQueryable<ServiceOrder> Late(IAppDbContext db, IQueryable<ServiceOrder> orders, DateOnly today) =>
        orders.Where(o => o.Status != ServiceOrderStatus.Delivered &&
            db.ServiceIntakes.Any(i => i.OrderId == o.Id && i.EstimatedDelivery < today));

    public static IQueryable<IncomeEntry> SaleIncome(IQueryable<Sale> sales) =>
        sales.Select(s => new IncomeEntry(s.SoldAt, s.Lines.Sum(l => l.Quantity * l.UnitPrice)));

    public static IQueryable<IncomeEntry> ServiceIncome(IQueryable<ServiceOrder> orders) =>
        orders.Where(o => o.DeliveredAt != null && (o.Payment == null || o.Payment != DeliveryPayment.Warranty))
            .Select(o => new IncomeEntry(o.DeliveredAt!.Value,
                (o.ServiceCost > 0 ? o.ServiceCost : o.EstimatedCost ?? 0) + o.MaterialsCharged));

    public sealed record IncomeEntry(DateTimeOffset At, decimal Amount);
}

internal sealed class OwnerHomeHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, TimeProvider clock)
    : IHandler<OwnerHomeQuery, OwnerHomeSummary>
{
    public async Task<Result<OwnerHomeSummary>> Handle(OwnerHomeQuery query, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } company) return Guard.NoCompany;
        var zoneId = await db.Companies.Where(c => c.Id == company).Select(c => c.TimeZone).SingleAsync(ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var now = clock.GetUtcNow();
        var local = TimeZoneInfo.ConvertTime(now, zone).DateTime;
        var today = DateOnly.FromDateTime(local);
        DateTime firstDay;
        DateTime previousStart;
        DateTime previousEnd;
        switch (query.Period)
        {
            case "hoy":
                firstDay = local.Date;
                previousStart = firstDay.AddDays(-1);
                previousEnd = local.AddDays(-1);
                break;
            case "semana":
                firstDay = local.Date.AddDays(-(((int)local.DayOfWeek + 6) % 7));
                previousStart = firstDay.AddDays(-7);
                previousEnd = local.AddDays(-7);
                break;
            case null or "mes":
                firstDay = local.Date.AddDays(1 - local.Day);
                previousStart = firstDay.AddMonths(-1);
                previousEnd = local.AddMonths(-1);
                break;
            default:
                return Error.Validation("inicio.periodo", "El periodo debe ser hoy, semana o mes.");
        }

        var start = OwnerHomeData.Utc(firstDay, zone);
        var previousFrom = OwnerHomeData.Utc(previousStart, zone);
        var previousTo = OwnerHomeData.Utc(previousEnd, zone);
        var branches = await db.Branches.Where(b => b.CompanyId == company && b.IsActive)
            .OrderBy(b => b.Name).Select(b => new OwnerHomeBranch(b.Id, b.Name)).ToListAsync(ct);
        if (query.BranchId is { } branch && branches.All(b => b.Id != branch))
            return OwnerHomeData.InvalidBranch;

        var canSell = user.HasPermission(Module.Sales, PermissionAction.View);
        var canService = user.HasPermission(Module.Service, PermissionAction.View);
        var sales = OwnerHomeData.Sales(db, company, query.BranchId);
        var orders = OwnerHomeData.Orders(db, company, query.BranchId);
        var currentSales = sales.Where(s => s.SoldAt >= start && s.SoldAt <= now);
        var previousSales = sales.Where(s => s.SoldAt >= previousFrom && s.SoldAt <= previousTo);
        var income = new List<OwnerHomeData.IncomeEntry>();
        var previousIncome = 0m;
        var debts = new List<OwnerHomeDebt>();
        decimal? margin = null, marginDifference = null, ticket = null;
        var missing = 0;

        if (canSell)
        {
            var receipts = await OwnerHomeData.SaleIncome(currentSales).ToListAsync(ct);
            income.AddRange(receipts);
            previousIncome += await previousSales.SelectMany(s => s.Lines).SumAsync(l => l.Quantity * l.UnitPrice, ct);
            if (receipts.Count > 0) ticket = receipts.Average(e => e.Amount);
            var costs = await Margin(currentSales, ct);
            margin = costs.Percent;
            missing = costs.Missing;
            var oldMargin = (await Margin(previousSales, ct)).Percent;
            marginDifference = margin - oldMargin;
            var credit = await sales.Where(s => s.SoldAt <= now && (s.PaymentMethod.ToLower().Contains("días") || s.PaymentMethod.ToLower().Contains("dias")))
                .Select(s => new
                {
                    s.Id, s.Establishment, s.EmissionPoint, s.Sequence, s.CustomerId, s.PaymentMethod,
                    Balance = s.Lines.Sum(l => l.Quantity * l.UnitPrice) - s.Payments.Sum(p => p.Amount),
                }).Where(s => s.Balance > 0).ToListAsync(ct);
            var names = await Names(credit.Select(s => s.CustomerId), ct);
            debts.AddRange(credit.Where(s => Sale.CreditDays(s.PaymentMethod) != null).Select(s => new OwnerHomeDebt(
                s.Id, $"{s.Establishment}-{s.EmissionPoint}-{s.Sequence:D9}", names.GetValueOrDefault(s.CustomerId, "Cliente"), s.Balance, false)));
        }

        int? open = null, ready = null;
        var late = 0;
        if (canService)
        {
            income.AddRange(await OwnerHomeData.ServiceIncome(orders.Where(o => o.DeliveredAt >= start && o.DeliveredAt <= now)).ToListAsync(ct));
            previousIncome += (await OwnerHomeData.ServiceIncome(orders.Where(o => o.DeliveredAt >= previousFrom && o.DeliveredAt <= previousTo))
                .ToListAsync(ct)).Sum(e => e.Amount);
            var active = orders.Where(o => o.Status != ServiceOrderStatus.Delivered);
            open = await active.CountAsync(ct);
            ready = await active.CountAsync(o => o.Status == ServiceOrderStatus.ReadyForDelivery, ct);
            late = await OwnerHomeData.Late(db, orders, today).CountAsync(ct);
            var delivered = await orders.Where(o => o.Status == ServiceOrderStatus.Delivered && o.DeliveredAt <= now &&
                (o.Payment == null || o.Payment != DeliveryPayment.Warranty))
                .Select(o => new
                {
                    o.Id, o.Number, o.Prefix, o.CustomerId,
                    Balance = (o.ServiceCost > 0 ? o.ServiceCost : o.EstimatedCost ?? 0) + o.MaterialsCharged - o.AdvancePaid,
                }).Where(o => o.Balance > 0).ToListAsync(ct);
            var names = await Names(delivered.Select(o => o.CustomerId), ct);
            debts.AddRange(delivered.Select(o => new OwnerHomeDebt(o.Id, ServiceOrder.FormatCode(o.Number, o.Prefix),
                names.GetValueOrDefault(o.CustomerId, "Cliente"), o.Balance, true)));
        }

        int? customers = null;
        decimal? repeat = null;
        if (user.HasPermission(Module.Customers, PermissionAction.View))
        {
            var created = db.Customers.Where(c => c.CompanyId == company && c.CreatedAt >= start && c.CreatedAt <= now);
            if (query.BranchId != null)
                created = created.Where(c => (canSell && sales.Any(s => s.CustomerId == c.Id && s.SoldAt <= now)) ||
                    (canService && orders.Any(o => o.CustomerId == c.Id && o.ReceivedAt <= now)));
            customers = await created.CountAsync(ct);
            if (canSell && customers > 0)
            {
                var returned = await created.CountAsync(c => sales.Count(s => s.CustomerId == c.Id && s.SoldAt <= now) >= 2, ct);
                repeat = 100m * returned / customers.Value;
            }
        }

        var spark = new decimal[6];
        var span = Math.Max(1, (now - start).TotalSeconds);
        foreach (var entry in income)
        {
            var index = Math.Clamp((int)((entry.At - start).TotalSeconds / span * spark.Length), 0, spark.Length - 1);
            spark[index] += entry.Amount;
        }
        var total = income.Sum(e => e.Amount);
        var hasIncome = canSell || canService;
        return new OwnerHomeSummary(now, branches, hasIncome ? total : null,
            previousIncome > 0 ? 100 * (total - previousIncome) / previousIncome : null,
            spark, hasIncome ? debts.Sum(d => d.Balance) : null, debts.Count(d => d.Service), open, ready, late,
            margin, marginDifference, ticket, missing, customers, repeat,
            query.Details ? [.. debts.OrderByDescending(d => d.Balance).ThenBy(d => d.Reference)] : null);
    }

    private async Task<Dictionary<Guid, string>> Names(IEnumerable<Guid> customerIds, CancellationToken ct)
    {
        var ids = customerIds.Distinct().ToArray();
        return await db.Customers.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
    }

    private async Task<(decimal? Percent, int Missing)> Margin(IQueryable<Sale> sales, CancellationToken ct)
    {
        var totals = await sales.SelectMany(s => s.Lines).GroupBy(l => l.ProductId)
            .Select(g => new { Product = g.Key, Sales = g.Sum(l => l.Quantity * l.UnitPrice), Units = g.Sum(l => l.Quantity) })
            .ToListAsync(ct);
        var ids = totals.Select(t => t.Product).ToArray();
        var costs = await db.Products.Where(p => ids.Contains(p.Id) && p.Cost > 0)
            .ToDictionaryAsync(p => p.Id, p => p.Cost, ct);
        var known = totals.Where(t => costs.ContainsKey(t.Product)).ToArray();
        var salesWithCost = known.Sum(t => t.Sales);
        return (salesWithCost > 0 ? 100 * (salesWithCost - known.Sum(t => t.Units * costs[t.Product])) / salesWithCost : null,
            totals.Count - known.Length);
    }
}
