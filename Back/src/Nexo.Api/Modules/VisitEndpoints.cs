using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Visits;
using Nexo.Domain.Identity;
using Nexo.Domain.Visits;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public static class VisitEndpoints
{
    public static RouteGroupBuilder MapVisits(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/visits").WithTags("Visitas");
        const Module m = Module.Visits;

        g.MapGet("/", (Guid? assignedUserId, VisitStatus? status, string? province, DateOnly? from, DateOnly? to, bool? openOnly, bool? withNextAction,
            IHandler<ListVisitsQuery, IReadOnlyList<VisitDto>> h, CancellationToken ct) =>
            h.Run(new ListVisitsQuery(assignedUserId, status, province, from, to, openOnly ?? false, withNextAction ?? false), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapGet("/summary", (Guid? assignedUserId, string? province, IHandler<VisitsSummaryQuery, VisitsSummary> h, CancellationToken ct) =>
            h.Run(new VisitsSummaryQuery(assignedUserId, province), ct)).RequirePermission(m, PermissionAction.View);
        g.MapGet("/options", (IHandler<VisitOptionsQuery, VisitOptions> h, CancellationToken ct) => h.Run(new VisitOptionsQuery(), ct))
            .RequirePermission(m, PermissionAction.Create);
        g.MapPost("/", (CreateVisitCommand body, IHandler<CreateVisitCommand, Guid> h, CancellationToken ct) => h.Run(body, ct))
            .RequirePermission(m, PermissionAction.Create);

        // La persona asignada ve y cierra sus visitas aunque su rol no tenga el módulo (por ejemplo, un técnico).
        g.MapGet("/mine", (IHandler<MyVisitsQuery, IReadOnlyList<VisitDto>> h, CancellationToken ct) => h.Run(new MyVisitsQuery(), ct))
            .RequireAuthorization(NexoPolicies.CompanyMember);
        g.MapGet("/{id:guid}", (Guid id, IHandler<GetVisitQuery, VisitDto> h, CancellationToken ct) => h.Run(new GetVisitQuery(id), ct))
            .RequireAuthorization(NexoPolicies.CompanyMember);
        g.MapPost("/{id:guid}/start", (Guid id, IHandler<StartVisitCommand, Done> h, CancellationToken ct) => h.Run(new StartVisitCommand(id), ct))
            .RequireAuthorization(NexoPolicies.CompanyMember);
        g.MapPost("/{id:guid}/progress", (Guid id, SaveVisitProgressCommand body, IHandler<SaveVisitProgressCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { VisitId = id }, ct)).RequireAuthorization(NexoPolicies.CompanyMember);
        g.MapPost("/{id:guid}/complete", (Guid id, CompleteVisitCommand body, IHandler<CompleteVisitCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { VisitId = id }, ct)).RequireAuthorization(NexoPolicies.CompanyMember);
        g.MapPost("/{id:guid}/reschedule", (Guid id, RescheduleVisitCommand body, IHandler<RescheduleVisitCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { VisitId = id }, ct)).RequireAuthorization(NexoPolicies.CompanyMember);
        g.MapPost("/{id:guid}/cancel", (Guid id, CancelVisitCommand body, IHandler<CancelVisitCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { VisitId = id }, ct)).RequireAuthorization(NexoPolicies.CompanyMember);
        g.MapPost("/{id:guid}/attachments", (Guid id, AddVisitAttachmentCommand body, IHandler<AddVisitAttachmentCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { VisitId = id }, ct)).RequireAuthorization(NexoPolicies.CompanyMember);
        g.MapPost("/{id:guid}/follow-ups", (Guid id, CreateVisitFollowUpCommand body, IHandler<CreateVisitFollowUpCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { VisitId = id }, ct)).RequireAuthorization(NexoPolicies.CompanyMember);
        return api;
    }
}
