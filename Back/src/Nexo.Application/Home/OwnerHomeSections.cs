using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Service;

namespace Nexo.Application.Home;

public sealed record OwnerIncomeQuery(string? Month, Guid? BranchId, string? Period);
public sealed record OwnerIncomeDay(DateOnly Date, decimal Sales, decimal Service, bool Future, bool Today);
public sealed record OwnerIncome(string Month, string Period, IReadOnlyList<OwnerIncomeDay> Days,
    decimal Sales, decimal Service, decimal? Goal, decimal? GoalProgress);
public sealed record OwnerWorkshopQuery(Guid? BranchId);
public sealed record OwnerWorkshopStage(string Key, int Total);
public sealed record OwnerWorkshop(IReadOnlyList<OwnerWorkshopStage> Stages, int Total, int Late);
public sealed record SaveOwnerGoal(decimal? Amount);

internal sealed class OwnerIncomeHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, TimeProvider clock)
    : IHandler<OwnerIncomeQuery, OwnerIncome>
{
    public async Task<Result<OwnerIncome>> Handle(OwnerIncomeQuery query, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        if (!await OwnerHomeData.HasBranch(db, companyId, query.BranchId, ct)) return OwnerHomeData.InvalidBranch;
        var company = await db.Companies.Where(c => c.Id == companyId)
            .Select(c => new { c.TimeZone, c.MetaMensual }).SingleAsync(ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(company.TimeZone);
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var month = new DateOnly(today.Year, today.Month, 1);
        if (query.Month is not null && !DateOnly.TryParseExact(query.Month + "-01", "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out month))
            return Error.Validation("inicio.mes", "Indica el mes en formato AAAA-MM.");

        var period = query.Period ?? "mes";
        if (period is not ("hoy" or "semana" or "mes"))
            return Error.Validation("inicio.periodo", "El periodo debe ser hoy, semana o mes.");
        if (month.Year is < 1900 or > 9998)
            return Error.Validation("inicio.mes", "El mes está fuera del rango permitido.");

        var nextMonth = month.AddMonths(1);
        var start = period switch
        {
            "hoy" => today,
            "semana" => today.AddDays(-(((int)today.DayOfWeek + 6) % 7)),
            _ => month,
        };
        var end = period switch { "hoy" => start.AddDays(1), "semana" => start.AddDays(7), _ => nextMonth };
        var from = OwnerHomeData.Utc((start < month ? start : month).ToDateTime(TimeOnly.MinValue), zone);
        var until = OwnerHomeData.Utc((end > nextMonth ? end : nextMonth).ToDateTime(TimeOnly.MinValue), zone);

        List<OwnerHomeData.IncomeEntry> sales = [];
        List<OwnerHomeData.IncomeEntry> service = [];
        if (user.HasPermission(Module.Sales, PermissionAction.View))
            sales = await OwnerHomeData.SaleIncome(OwnerHomeData.Sales(db, companyId, query.BranchId)
                .Where(s => s.SoldAt >= from && s.SoldAt < until && s.SoldAt <= now)).ToListAsync(ct);
        if (user.HasPermission(Module.Service, PermissionAction.View))
            service = await OwnerHomeData.ServiceIncome(OwnerHomeData.Orders(db, companyId, query.BranchId)
                .Where(o => o.DeliveredAt >= from && o.DeliveredAt < until && o.DeliveredAt <= now)).ToListAsync(ct);

        var salesByDay = ByDay(sales, zone);
        var serviceByDay = ByDay(service, zone);
        var days = Enumerable.Range(0, end.DayNumber - start.DayNumber).Select(offset =>
        {
            var day = start.AddDays(offset);
            return new OwnerIncomeDay(day, salesByDay.GetValueOrDefault(day), serviceByDay.GetValueOrDefault(day), day > today, day == today);
        }).ToArray();
        var monthlyTotal = salesByDay.Concat(serviceByDay).Where(d => d.Key >= month && d.Key < nextMonth).Sum(d => d.Value);
        return new OwnerIncome(month.ToString("yyyy-MM", CultureInfo.InvariantCulture), period, days, days.Sum(d => d.Sales),
            days.Sum(d => d.Service), company.MetaMensual, company.MetaMensual is > 0 ? 100 * monthlyTotal / company.MetaMensual : null);
    }

    private static Dictionary<DateOnly, decimal> ByDay(IEnumerable<OwnerHomeData.IncomeEntry> entries, TimeZoneInfo zone) =>
        entries.GroupBy(e => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(e.At, zone).DateTime))
            .ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));
}

internal sealed class OwnerWorkshopHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, TimeProvider clock)
    : IHandler<OwnerWorkshopQuery, OwnerWorkshop>
{
    public async Task<Result<OwnerWorkshop>> Handle(OwnerWorkshopQuery query, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } company) return Guard.NoCompany;
        if (!user.HasPermission(Module.Service, PermissionAction.View))
            return Error.Forbidden("inicio.taller", "No tienes permiso para ver el taller.");
        if (!await OwnerHomeData.HasBranch(db, company, query.BranchId, ct)) return OwnerHomeData.InvalidBranch;
        var zone = await db.Companies.Where(c => c.Id == company).Select(c => c.TimeZone).SingleAsync(ct);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(clock.GetUtcNow(), zone).DateTime);
        var orders = OwnerHomeData.Orders(db, company, query.BranchId);
        var active = await orders.Where(o => o.Status != ServiceOrderStatus.Delivered)
            .GroupBy(o => new { o.Status, o.WaitingForParts })
            .Select(g => new { g.Key.Status, g.Key.WaitingForParts, Count = g.Count() }).ToListAsync(ct);
        int Count(ServiceOrderStatus status) => active.Where(o => !o.WaitingForParts && o.Status == status).Sum(o => o.Count);

        OwnerWorkshopStage[] stages =
        [
            new("Received", Count(ServiceOrderStatus.Received)),
            new("Diagnosing", Count(ServiceOrderStatus.Diagnosing)),
            new("PendingApproval", Count(ServiceOrderStatus.PendingApproval)),
            new("WaitingForParts", active.Where(o => o.WaitingForParts).Sum(o => o.Count)),
            new("Repairing", Count(ServiceOrderStatus.Repairing)),
            new("ReadyForDelivery", Count(ServiceOrderStatus.ReadyForDelivery)),
        ];
        return new OwnerWorkshop(stages, active.Sum(o => o.Count), await OwnerHomeData.Late(db, orders, today).CountAsync(ct));
    }
}

internal sealed class SaveOwnerGoalHandler(IAppDbContext db, ITenantContext tenant) : IHandler<SaveOwnerGoal, Done>
{
    public async Task<Result<Done>> Handle(SaveOwnerGoal command, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        var company = await db.Companies.SingleAsync(c => c.Id == companyId, ct);
        var result = company.SetMonthlyGoal(command.Amount);
        if (result.Error is { } error) return error;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}
