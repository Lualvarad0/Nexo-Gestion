using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Home;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

internal static class OwnerHomeEndpoints
{
    public static void MapOwnerHome(this WebApplication app)
    {
        var home = app.MapGroup("/api/inicio/propietario").WithTags("Inicio del propietario")
            .RequireAuthorization(NexoPolicies.OwnerOrAdministrator);
        home.MapGet("/resumen", (string? periodo, Guid? sucursalId, bool? detalle, IHandler<OwnerHomeQuery, OwnerHomeSummary> handler,
            CancellationToken ct) => handler.Run(new OwnerHomeQuery(periodo, sucursalId, detalle ?? false), ct));
    }
}
