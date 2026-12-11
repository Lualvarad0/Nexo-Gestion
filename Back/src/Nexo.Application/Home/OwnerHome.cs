using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Service;

namespace Nexo.Application.Home;

public sealed record OwnerHomeQuery(string? Period, Guid? BranchId);
public sealed record OwnerHomeBranch(Guid Id, string Name);
public sealed record OwnerHomeSummary(DateTimeOffset UpdatedAt, IReadOnlyList<OwnerHomeBranch> Branches, decimal? SalesTotal,
    decimal? SalesBalance, int? OpenOrders, int? ReadyOrders);

internal sealed class OwnerHomeHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, TimeProvider clock)
    : IHandler<OwnerHomeQuery, OwnerHomeSummary>
{
    public async Task<Result<OwnerHomeSummary>> Handle(OwnerHomeQuery query, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        var zoneId = await db.Companies.Where(c => c.Id == companyId).Select(c => c.TimeZone).SingleAsync(ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var firstDay = query.Period switch
        {
            "hoy" => today,
            "semana" => today.AddDays(-(((int)today.DayOfWeek + 6) % 7)),
            null or "mes" => new DateOnly(today.Year, today.Month, 1),
            _ => (DateOnly?)null,
        };
        if (firstDay is null) return Error.Validation("inicio.periodo", "El periodo debe ser hoy, semana o mes.");
        var start = TimeZoneInfo.ConvertTimeToUtc(firstDay.Value.ToDateTime(TimeOnly.MinValue), zone);
        var branches = await db.Branches.Where(b => b.CompanyId == companyId && b.IsActive)
            .OrderBy(b => b.Name).Select(b => new OwnerHomeBranch(b.Id, b.Name)).ToListAsync(ct);
        if (query.BranchId is { } requestedBranch && branches.All(b => b.Id != requestedBranch))
            return Error.Validation("inicio.sucursal", "Elige una sucursal activa de esta empresa.");

        decimal? salesTotal = null;
        decimal? salesBalance = null;
        if (user.HasPermission(Module.Sales, PermissionAction.View))
        {
            var sales = db.Sales.Where(s => s.CompanyId == companyId);
            if (query.BranchId is { } branch)
                sales = sales.Where(s => db.Locations.Any(l => l.Id == s.LocationId && l.BranchId == branch));
            var totals = await sales.Where(s => s.SoldAt >= start && s.SoldAt <= now)
                .Select(s => new
                {
                    Total = s.Lines.Sum(l => l.Quantity * l.UnitPrice),
                    Paid = s.Payments.Sum(p => p.Amount),
                }).ToListAsync(ct);
            salesTotal = totals.Sum(s => s.Total);
            salesBalance = totals.Sum(s => Math.Max(0, s.Total - s.Paid));
        }

        int? openOrders = null;
        int? readyOrders = null;
        if (user.HasPermission(Module.Service, PermissionAction.View))
        {
            var orders = db.ServiceOrders.Where(o => o.CompanyId == companyId && o.Status != ServiceOrderStatus.Delivered);
            if (query.BranchId is { } branch)
                orders = orders.Where(o => o.BranchId == branch);
            var counts = await orders.GroupBy(o => o.Status).Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync(ct);
            openOrders = counts.Sum(g => g.Count);
            readyOrders = counts.Where(g => g.Status == ServiceOrderStatus.ReadyForDelivery).Sum(g => g.Count);
        }

        return new OwnerHomeSummary(now, branches, salesTotal, salesBalance, openOrders, readyOrders);
    }
}
