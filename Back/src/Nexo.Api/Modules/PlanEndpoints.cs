using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Platform;

namespace Nexo.Api.Modules;

public static class PlanEndpoints
{
    public static void MapPlans(this RouteGroupBuilder platform)
    {
        platform.MapGet("/plans", (IHandler<ListPlansQuery, IReadOnlyList<PlanItem>> h, CancellationToken ct) => h.Run(new ListPlansQuery(), ct));
        platform.MapGet("/plans/billing", (IHandler<BillingQuery, BillingState> h, CancellationToken ct) => h.Run(new BillingQuery(), ct));
        platform.MapPut("/plans/billing", (SetBillingCommand body, IHandler<SetBillingCommand, BillingState> h, CancellationToken ct) => h.Run(body, ct));
        platform.MapPut("/companies/{id:guid}/subscription", (Guid id, AssignPlanCommand body, IHandler<AssignPlanCommand, CompanyListItem> h, CancellationToken ct) =>
            h.Run(body with { CompanyId = id }, ct));
    }
}
