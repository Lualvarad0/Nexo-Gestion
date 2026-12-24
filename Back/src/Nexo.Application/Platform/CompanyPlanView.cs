using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Team;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;

namespace Nexo.Application.Platform;

public sealed record MyPlanQuery;

/// <summary>Lo usado de un límite. Un límite nulo significa «sin límite».</summary>
public sealed record PlanUsage(string Key, string Label, long Used, long? Limit);

/// <summary>El plan como lo ve la empresa: qué incluye y cuánto usa. No lleva precios, motivos ni ningún dato de pago.</summary>
public sealed record MyPlan(string Name, string Tagline, string Color, PlanPayment Payment, DateOnly? Until, int SupportHours, LimitState State, DateTimeOffset? GraceEndsAt,
    IReadOnlyList<PlanUsage> Usage, IReadOnlyList<PlanModuleItem> Modules);

internal sealed class MyPlanHandler(IAppDbContext db, ITenantContext tenant, TimeProvider clock) : IHandler<MyPlanQuery, MyPlan>
{
    public async Task<Result<MyPlan>> Handle(MyPlanQuery q, CancellationToken ct)
    {
        var company = await db.Companies.AsNoTracking().SingleOrDefaultAsync(c => c.Id == tenant.CompanyId, ct);
        if (company?.Plan is not { } plan || company.Subscription is not { } terms) return Error.NotFound("plan.missing", "Tu empresa todavía no tiene un plan.");
        var now = clock.GetUtcNow();
        var quota = await InvitationQuota.Read(db, company, now, ct);
        return new MyPlan(plan.Name, plan.Tagline, plan.Color, terms.Payment, terms.Until, plan.SupportHours, quota.State, quota.GraceEndsAt,
        [
            new("users", "Usuarios", quota.Used, quota.Limit),
            new("branches", "Sucursales", await db.Branches.CountAsync(b => b.CompanyId == company.Id && b.IsActive, ct), plan.MaxBranches),
            new("storage", "Fotos y PDF", await PlanLimits.StorageBytesAsync(db, company.Id, ct), plan.StorageGb is { } gb ? gb * (1L << 30) : null),
            new("orders", "Órdenes este mes", await PlanLimits.OrdersThisMonthAsync(db, company.Id, now, ct), plan.OrdersPerMonth),
        ], PlanItem.From(plan).Modules);
    }
}
