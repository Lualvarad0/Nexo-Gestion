using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Platform;

namespace Nexo.Api.Modules;

public static class PlanEndpoints
{
    public static void MapPlans(this RouteGroupBuilder platform)
    {
        platform.MapGet("/plans", (IHandler<ListPlansQuery, IReadOnlyList<PlanItem>> h, CancellationToken ct) => h.Run(new ListPlansQuery(), ct));
    }
}
