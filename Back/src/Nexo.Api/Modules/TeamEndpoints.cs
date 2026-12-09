using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Team;
using Nexo.Domain.Identity;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public static class TeamEndpoints
{
    public static RouteGroupBuilder MapTeam(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/team").WithTags("Equipo y permisos");
        const Module m = Module.Team;

        g.MapGet("/summary", (Guid? branchId, IHandler<TeamSummaryQuery, TeamSummary> h, CancellationToken ct) => h.Run(new TeamSummaryQuery(branchId), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapGet("/options", (IHandler<TeamOptionsQuery, TeamOptions> h, CancellationToken ct) => h.Run(new TeamOptionsQuery(), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapGet("/members", (MembershipStatus? status, IHandler<ListMembersQuery, IReadOnlyList<MemberDto>> h, CancellationToken ct) =>
            h.Run(new ListMembersQuery(status), ct)).RequirePermission(m, PermissionAction.View);
        g.MapPut("/members/{userId:guid}/role", (Guid userId, ChangeMemberRoleCommand body, IHandler<ChangeMemberRoleCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { UserId = userId }, ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPut("/members/{userId:guid}/assignment", (Guid userId, UpdateMemberAssignmentCommand body, IHandler<UpdateMemberAssignmentCommand, Done> h,
            CancellationToken ct) => h.Run(body with { UserId = userId }, ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPut("/members/{userId:guid}/status", (Guid userId, SetMemberStatusCommand body, IHandler<SetMemberStatusCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { UserId = userId }, ct)).RequirePermission(m, PermissionAction.Edit);

        g.MapGet("/teams", (IHandler<ListTeamsQuery, IReadOnlyList<WorkTeamDto>> h, CancellationToken ct) => h.Run(new ListTeamsQuery(), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapPost("/teams", (SaveTeamCommand body, IHandler<SaveTeamCommand, Guid> h, CancellationToken ct) => h.Run(body with { Id = null }, ct))
            .RequirePermission(m, PermissionAction.Create);
        g.MapPut("/teams/{id:guid}", (Guid id, SaveTeamCommand body, IHandler<SaveTeamCommand, Guid> h, CancellationToken ct) => h.Run(body with { Id = id }, ct))
            .RequirePermission(m, PermissionAction.Edit);
        g.MapDelete("/teams/{id:guid}", (Guid id, IHandler<DeleteTeamCommand, Done> h, CancellationToken ct) => h.Run(new DeleteTeamCommand(id), ct))
            .RequirePermission(m, PermissionAction.Delete);

        g.MapGet("/invitations", (IHandler<ListMemberInvitationsQuery, IReadOnlyList<MemberInvitationDto>> h, CancellationToken ct) =>
            h.Run(new ListMemberInvitationsQuery(), ct)).RequirePermission(m, PermissionAction.View);
        g.MapPost("/invitations", (InviteMembersCommand body, IHandler<InviteMembersCommand, InviteResult> h, CancellationToken ct) => h.Run(body, ct))
            .RequirePermission(m, PermissionAction.Create);
        g.MapPost("/invitations/{id:guid}/resend", (Guid id, IHandler<ResendMemberInvitationCommand, Done> h, CancellationToken ct) =>
            h.Run(new ResendMemberInvitationCommand(id), ct)).RequirePermission(m, PermissionAction.Create);
        g.MapPost("/invitations/{id:guid}/revoke", (Guid id, IHandler<RevokeMemberInvitationCommand, Done> h, CancellationToken ct) =>
            h.Run(new RevokeMemberInvitationCommand(id), ct)).RequirePermission(m, PermissionAction.Edit);

        g.MapGet("/roles", (IHandler<ListRolePermissionsQuery, IReadOnlyList<RolePermissionRow>> h, CancellationToken ct) => h.Run(new ListRolePermissionsQuery(), ct))
            .RequirePermission(m, PermissionAction.View);
        return api;
    }
}
