using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;

namespace Nexo.Application.Platform;

public sealed record GetCompanySummary(Guid Id);
public sealed record CompanyHealthPoint(string Text, string Tone);
public sealed record CompanySummary(
    CompanyListItem Company, int Orders30Days, decimal? OrdersVariation, decimal Sales30Days, decimal? SalesVariation,
    int[] DailyOrders, decimal[] DailySales, DateTimeOffset? NextCharge, IReadOnlyList<CompanyHealthPoint> Health,
    string TimeZone, string Currency, int Customers, int Products, int ServiceOrders);

internal sealed class GetCompanySummaryHandler(ISystemDbContext db, TimeProvider clock)
    : IHandler<GetCompanySummary, CompanySummary>
{
    public async Task<Result<CompanySummary>> Handle(GetCompanySummary query, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var companies = db.Companies.Where(c => c.Id == query.Id);
        var company = (await PlatformShared.ListAsync(db, companies, now, ct)).SingleOrDefault();
        if (company is null) return PlatformShared.CompanyNotFound;

        var details = await companies.Select(c => new
        {
            c.TimeZone, c.Currency,
            Customers = db.Customers.Count(x => x.CompanyId == c.Id),
            Products = db.Products.Count(x => x.CompanyId == c.Id),
            Orders = db.ServiceOrders.Count(x => x.CompanyId == c.Id)
        }).SingleAsync(ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(details.TimeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        DateTimeOffset StartOfDay(DateOnly date) => TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue), zone);
        var current = StartOfDay(today.AddDays(-29));
        var previous = StartOfDay(today.AddDays(-59));
        var end = StartOfDay(today.AddDays(1));
        var orders = await db.ServiceOrders.Where(o => o.CompanyId == query.Id && o.ReceivedAt >= previous && o.ReceivedAt < end)
            .Select(o => o.ReceivedAt).ToListAsync(ct);
        var sales = await db.Sales.Where(s => s.CompanyId == query.Id && s.SoldAt >= previous && s.SoldAt < end)
            .Select(s => new { s.SoldAt, Lines = s.Lines.Select(l => new { l.Quantity, l.UnitPrice }).ToList() })
            .ToListAsync(ct);
        var totals = sales.Select(s => (s.SoldAt, Total: s.Lines.Sum(l => Math.Round(l.Quantity * l.UnitPrice, 2)))).ToArray();
        var orderCount = orders.Count(o => o >= current);
        var salesTotal = totals.Where(s => s.SoldAt >= current).Sum(s => s.Total);

        DateOnly LocalDay(DateTimeOffset time) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, zone).DateTime);
        var recentStart = StartOfDay(today.AddDays(-13));
        var days = Enumerable.Range(0, 14).Select(i => today.AddDays(i - 13)).ToArray();
        var ordersByDay = orders.Where(o => o >= recentStart).ToLookup(LocalDay);
        var salesByDay = totals.Where(s => s.SoldAt >= recentStart).ToLookup(s => LocalDay(s.SoldAt));

        var health = new List<CompanyHealthPoint>
        {
            company.Status == CompanyStatus.Active
                ? new("Cuenta activa", "green") : new("La cuenta requiere atención", "amber"),
        };
        if (company.UserLimit is > 0)
        {
            var percent = 100m * company.Users / company.UserLimit.Value;
            if (company.Users > company.UserLimit) health.Add(new($"Supera su plan: {company.Users} de {company.UserLimit} usuarios", "red"));
            else health.Add(new($"Usa el {percent:0} % del cupo de usuarios", percent >= 85 ? "amber" : "green"));
        }
        health.Add(company.LastActivity >= current
            ? new("Acceso en los últimos 30 días", "green") : new("Sin accesos en los últimos 30 días", "amber"));
        if (company.Invitation == OwnerInvitationState.Expired)
            health.Add(new("La invitación del propietario venció", "amber"));

        return new CompanySummary(company, orderCount, Variation(orderCount, orders.Count(o => o < current)),
            salesTotal, Variation(salesTotal, totals.Where(s => s.SoldAt < current).Sum(s => s.Total)),
            days.Select(day => ordersByDay[day].Count()).ToArray(),
            days.Select(day => salesByDay[day].Sum(s => s.Total)).ToArray(), null, health,
            details.TimeZone, details.Currency, details.Customers, details.Products, details.Orders);
    }

    private static decimal? Variation(decimal value, decimal previous) =>
        previous == 0 ? null : Math.Round(100 * (value - previous) / previous);
}
