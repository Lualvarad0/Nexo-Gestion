using Nexo.Api.Common;
using Nexo.Application.Calendar;
using Nexo.Application.Common;
using Nexo.Domain.Identity;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public static class CalendarEndpoints
{
    public static RouteGroupBuilder MapCalendar(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/calendar").WithTags("Calendario");
        const Module m = Module.Calendar;

        g.MapGet("/", (DateOnly from, DateOnly to, Guid? personId, string? area, IHandler<CalendarQuery, IReadOnlyList<CalendarItem>> h, CancellationToken ct) =>
            h.Run(new CalendarQuery(from, to, personId, area), ct)).RequirePermission(m, PermissionAction.View);
        g.MapGet("/options", (IHandler<CalendarOptionsQuery, CalendarOptions> h, CancellationToken ct) => h.Run(new CalendarOptionsQuery(), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapPost("/conflicts", (CheckConflictsQuery body, IHandler<CheckConflictsQuery, ConflictCheck> h, CancellationToken ct) => h.Run(body, ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapPost("/events", (SaveEventCommand body, IHandler<SaveEventCommand, Guid> h, CancellationToken ct) => h.Run(body with { Id = null }, ct))
            .RequirePermission(m, PermissionAction.Create);
        g.MapPut("/events/{id:guid}", (Guid id, SaveEventCommand body, IHandler<SaveEventCommand, Guid> h, CancellationToken ct) =>
            h.Run(body with { Id = id }, ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/events/{id:guid}/cancel", (Guid id, CancelEventCommand body, IHandler<CancelEventCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { EventId = id }, ct)).RequirePermission(m, PermissionAction.Edit);
        return api;
    }
}
