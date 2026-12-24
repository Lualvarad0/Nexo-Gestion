using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;

namespace Nexo.Application.Platform;

public sealed record PlanModuleItem(PlanModule Key, string Label, bool Included);

public sealed record PlanItem(string Key, string Name, string Tagline, string Color, decimal MonthlyPrice, decimal YearlyPrice, int? MaxUsers, int? MaxBranches,
    int? StorageGb, int? OrdersPerMonth, int SupportHours, IReadOnlyList<PlanModuleItem> Modules, decimal? NextMonthlyPrice, decimal? NextYearlyPrice,
    DateTimeOffset? NextPriceAt)
{
    public static PlanItem From(Plan p) => new(p.Key, p.Name, p.Tagline, p.Color, p.MonthlyPrice, p.YearlyPrice, p.MaxUsers, p.MaxBranches, p.StorageGb,
        p.OrdersPerMonth, p.SupportHours, [.. Enum.GetValues<PlanModule>().Select(m => new PlanModuleItem(m, Plan.Label(m), p.Includes(m)))],
        p.NextMonthlyPrice, p.NextYearlyPrice, p.NextPriceAt);
}

public sealed record ListPlansQuery;

internal sealed class ListPlansHandler(ISystemDbContext db) : IHandler<ListPlansQuery, IReadOnlyList<PlanItem>>
{
    public async Task<Result<IReadOnlyList<PlanItem>>> Handle(ListPlansQuery q, CancellationToken ct)
    {
        var plans = await db.Plans.AsNoTracking().OrderBy(p => p.Position).ToListAsync(ct);
        return Result.Success<IReadOnlyList<PlanItem>>([.. plans.Select(PlanItem.From)]);
    }
}
