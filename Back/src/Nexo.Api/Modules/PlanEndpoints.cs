using Nexo.Api.Common;
using Nexo.Api.Identity;
using Nexo.Application.Common;
using Nexo.Application.Platform;

namespace Nexo.Api.Modules;

public static class PlanEndpoints
{
    public static void MapPlans(this RouteGroupBuilder platform)
    {
        platform.MapGet("/plans", (IHandler<ListPlansQuery, IReadOnlyList<PlanItem>> h, CancellationToken ct) => h.Run(new ListPlansQuery(), ct));
        platform.MapPost("/plans", (SavePlanCommand body, IHandler<SavePlanCommand, PlanItem> h, CancellationToken ct) => h.Run(body with { Key = null }, ct));
        platform.MapPut("/plans/{key}", (string key, SavePlanCommand body, IHandler<SavePlanCommand, PlanItem> h, CancellationToken ct) => h.Run(body with { Key = key }, ct)).RequireRecentPassword();
        platform.MapPut("/plans/grace", (SetGraceCommand body, IHandler<SetGraceCommand, BillingState> h, CancellationToken ct) => h.Run(body, ct));
        platform.MapGet("/companies/{id:guid}/plan-history", (Guid id, IHandler<PlanHistoryQuery, IReadOnlyList<PlanHistoryItem>> h, CancellationToken ct) =>
            h.Run(new PlanHistoryQuery(id), ct));
        platform.MapGet("/plans/billing", (IHandler<BillingQuery, BillingState> h, CancellationToken ct) => h.Run(new BillingQuery(), ct));
        platform.MapPut("/plans/billing", (SetBillingCommand body, IHandler<SetBillingCommand, BillingState> h, CancellationToken ct) => h.Run(body, ct)).RequireRecentPassword();
        platform.MapPut("/companies/{id:guid}/subscription", (Guid id, AssignPlanCommand body, IHandler<AssignPlanCommand, CompanyListItem> h, CancellationToken ct) =>
            h.Run(body with { CompanyId = id }, ct)).RequireRecentPassword();
    }
}
