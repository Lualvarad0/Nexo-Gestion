using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Identity;

namespace Nexo.Api.Identity;

/// <summary>Mi perfil: cualquier persona con sesión (también el superadministrador) edita sus propios datos.</summary>
public static class ProfileEndpoints
{
    public static RouteGroupBuilder MapProfile(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/profile").WithTags("Mi perfil").RequireAuthorization();
        g.MapGet("/", (IHandler<GetProfileQuery, ProfileDto> h, CancellationToken ct) => h.Run(new GetProfileQuery(), ct));
        g.MapPut("/", (UpdateProfileCommand body, IHandler<UpdateProfileCommand, ProfileDto> h, CancellationToken ct) => h.Run(body, ct));
        g.MapPost("/password", (ChangePasswordCommand body, IHandler<ChangePasswordCommand, Done> h, CancellationToken ct) => h.Run(body, ct));
        g.MapPost("/sessions/{id:guid}/revoke", (Guid id, IHandler<RevokeSessionCommand, Done> h, CancellationToken ct) =>
            h.Run(new RevokeSessionCommand(id), ct));
        g.MapPost("/sessions/revoke-others", (IHandler<RevokeOtherSessionsCommand, Done> h, CancellationToken ct) =>
            h.Run(new RevokeOtherSessionsCommand(), ct));
        g.MapProfileExtras();
        return api;
    }

    public static void MapProfileExtras(this RouteGroupBuilder group)
    {
        group.MapProfileMedia();
        group.MapProfileNotifications();
        group.MapAlertPreferences();
        group.MapProfilePhone();
        group.MapDashboardLayouts();
    }
}
