using Nexo.Application.Visits;
using System.Globalization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Calendar;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Purchasing;
using Nexo.Domain.Sales;
using Nexo.Domain.Service;
using Nexo.Domain.Visits;

namespace Nexo.Application.Calendar;

/// <summary>
/// Qué es el elemento del calendario: Event (evento propio), Visit, ExpectedReception (orden de compra por recibir),
/// Reception (ingreso real), SalePickup (venta pendiente de retiro) o ServiceReady (equipo listo para retirar).
/// </summary>
public sealed record CalendarPerson(Guid Id, string Name);

public sealed record CalendarItem(
    string Id, string Kind, Guid? RefId, string Code, string Title, string Type, string Area, DateOnly Date, TimeOnly Start, TimeOnly End,
    bool AllDay, Guid? ResponsibleId, string Responsible, IReadOnlyList<CalendarPerson> Participants, IReadOnlyList<string> Guests,
    Guid? CustomerId, string? Customer, string? Place, string? Platform, string? Link, string? Resource, Guid? BranchId, string? Branch,
    string Status, bool Informative, bool Blocks, bool CanEdit, string? Notes);

public sealed record CalendarQuery(DateOnly From, DateOnly To, Guid? PersonId, string? Area);

public sealed record CalendarConflict(string Title, DateOnly Date, TimeOnly Start, TimeOnly End, string Why);

public sealed record CalendarSlot(DateOnly Date, TimeOnly Start, TimeOnly End);

public sealed record ConflictCheck(IReadOnlyList<CalendarConflict> Conflicts, IReadOnlyList<CalendarSlot> Suggestions);

public sealed record CheckConflictsQuery(DateOnly Date, TimeOnly Start, TimeOnly End, bool AllDay, Guid ResponsibleId, IReadOnlyList<Guid> Participants,
    string? Resource, Guid? ExcludeEventId);

public sealed record CalendarOptions(IReadOnlyList<CalendarPerson> People, IReadOnlyList<CalendarPerson> Branches,
    IReadOnlyList<CalendarPerson> Customers, IReadOnlyList<string> Resources, bool CanCreateCompanyEvents);

public sealed record CalendarOptionsQuery;

public sealed record GuestInput(string Name, string Email);

public sealed record SaveEventCommand(
    string Title, EventType Type, DateOnly Date, TimeOnly Start, TimeOnly End, bool AllDay, Guid ResponsibleUserId, IReadOnlyList<Guid> Participants,
    IReadOnlyList<GuestInput>? Guests, Guid? BranchId, Guid? CustomerId, string? Resource, string? Platform, string? Link, string? PlaceAddress,
    string? PlaceCity, string? PlaceReference, string? Notes, bool Notify)
{
    public Guid? Id { get; init; }
}

public sealed record CancelEventCommand(string? Reason)
{
    public Guid EventId { get; init; }
}

internal static class CalendarShared
{
    private static readonly CompanyRole[] SeeAllRoles = [CompanyRole.CompanyOwner, CompanyRole.CompanyAdmin, CompanyRole.GeneralManager, CompanyRole.Supervisor];

    public static bool SeesAll(ICurrentUser user) => user.IsSupportSession || (user.Role is { } r && SeeAllRoles.Contains(r));

    public static bool Can(ICurrentUser user, Module module, PermissionAction action = PermissionAction.View) =>
        user.HasPermission(module, action);

    public static string TypeLabel(EventType t) => t switch
    {
        EventType.InternalMeeting => "Reunión interna",
        EventType.InPersonMeeting => "Reunión presencial",
        EventType.VirtualMeeting => "Reunión virtual",
        EventType.CompanyEvent => "Evento fijo de empresa",
        _ => "Festivo",
    };

    public static string Area(EventType t) => t switch
    {
        EventType.CompanyEvent => "empresa",
        EventType.Holiday => "festivo",
        _ => "reuniones",
    };

    private static bool Overlaps(DateOnly date, TimeOnly start, TimeOnly end, bool allDay, CalendarItem x) =>
        x.Date == date && (allDay || x.AllDay || (start < x.End && x.Start < end));

    /// <summary>
    /// Todos los elementos del rango, sin filtrar por permisos: eventos propios y los que vienen de visitas, compras, ventas y
    /// servicio técnico (estos últimos son informativos, salvo las visitas, que ocupan a la persona asignada).
    /// </summary>
    public static async Task<List<CalendarItem>> ItemsAsync(IAppDbContext db, IUserDirectory users, ICurrentUser user, DateOnly from, DateOnly to,
        CancellationToken ct)
    {
        var events = await db.CalendarEvents.AsNoTracking().Include(e => e.Participants).Include(e => e.Guests)
            .Where(e => e.Date >= from && e.Date <= to).ToListAsync(ct);
        var visits = await db.Visits.AsNoTracking().Where(v => v.Date >= from && v.Date <= to).ToListAsync(ct);
        var orders = await db.PurchaseOrders.AsNoTracking()
            .Where(o => (o.Status == PurchaseOrderStatus.Sent || o.Status == PurchaseOrderStatus.PartiallyReceived) && o.ExpectedOn >= from && o.ExpectedOn <= to)
            .ToListAsync(ct);
        var fromAt = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-5));
        var toAt = new DateTimeOffset(to.ToDateTime(TimeOnly.MaxValue), TimeSpan.FromHours(-5));
        var receptions = await db.Receptions.AsNoTracking().Where(r => r.ReceivedAt >= fromAt.ToUniversalTime() && r.ReceivedAt <= toAt.ToUniversalTime())
            .ToListAsync(ct);
        var pickups = await db.Sales.AsNoTracking().Where(s => s.Delivery == SaleDelivery.PendingPickup).ToListAsync(ct);
        var ready = await db.ServiceOrders.AsNoTracking().Where(o => o.Status == ServiceOrderStatus.ReadyForDelivery).ToListAsync(ct);

        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5)).DateTime);
        var customerIds = events.Where(e => e.CustomerId != null).Select(e => e.CustomerId!.Value).Concat(visits.Select(v => v.CustomerId))
            .Concat(pickups.Select(s => s.CustomerId)).Concat(ready.Select(o => o.CustomerId)).Distinct().ToList();
        var customers = await db.Customers.IgnoreQueryFilters(["SoftDelete"]).Where(c => customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var suppliers = await db.Suppliers.IgnoreQueryFilters(["SoftDelete"]).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var branches = await db.Branches.ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var locations = await db.Locations.ToDictionaryAsync(l => l.Id, l => new { l.BranchId, l.Name, l.Responsible }, ct);
        var poById = await db.PurchaseOrders.AsNoTracking().Where(o => receptions.Select(r => r.PurchaseOrderId).Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, o => new { o.Code, o.SupplierId }, ct);
        var people = await users.GetAsync(events.SelectMany(e => e.Participants.Select(p => p.UserId).Append(e.ResponsibleUserId))
            .Concat(visits.Select(v => v.AssignedUserId)).Concat(receptions.Select(r => r.ReceivedByUserId))
            .Concat(pickups.Select(s => s.SoldByUserId)).Concat(ready.Select(o => o.TechnicianUserId)), ct);
        string Name(Guid id) => people.TryGetValue(id, out var u) ? u.FullName : "Usuario";
        CalendarPerson Person(Guid id) => new(id, Name(id));
        var canEditEvents = Can(user, Module.Calendar, PermissionAction.Edit);

        var items = new List<CalendarItem>();
        foreach (var e in events)
        {
            var place = e.PlaceAddress is null ? null : string.Join(", ", new[] { e.PlaceAddress, e.PlaceCity, e.PlaceReference }.Where(x => !string.IsNullOrWhiteSpace(x)));
            items.Add(new CalendarItem($"e-{e.Id}", "Event", e.Id, e.Code, e.Title, TypeLabel(e.Type), Area(e.Type), e.Date, e.Start, e.End, e.AllDay,
                e.ResponsibleUserId, Name(e.ResponsibleUserId), [.. e.Participants.Select(p => Person(p.UserId))],
                [.. e.Guests.Select(g => $"{g.Name} <{g.Email}>")],
                e.CustomerId, e.CustomerId is { } c ? customers.GetValueOrDefault(c) : null, place, e.Platform, e.Link, e.Resource, e.BranchId,
                e.BranchId is { } b ? branches.GetValueOrDefault(b) : null, e.Status.ToString(), false, e.BlocksEveryone,
                canEditEvents && (!e.BlocksEveryone || SeesAll(user)) && e.Status == EventStatus.Scheduled, e.Notes));
        }
        foreach (var v in visits)
        {
            var end = v.Time.AddMinutes(v.DurationMinutes) < v.Time ? new TimeOnly(23, 59) : v.Time.AddMinutes(v.DurationMinutes);
            items.Add(new CalendarItem($"v-{v.Id}", "Visit", v.Id, v.Code, $"Visita: {customers.GetValueOrDefault(v.CustomerId, "Cliente")}", FieldVisits.Type(v.VisitType),
                "visitas", v.Date, v.Time, end, false, v.AssignedUserId, Name(v.AssignedUserId), [Person(v.AssignedUserId)], [], v.CustomerId,
                customers.GetValueOrDefault(v.CustomerId), $"{v.Address}, {v.City}", null, null, null, null, null, v.Status.ToString(),
                false, false, false, v.Reason));
        }
        foreach (var o in orders)
        {
            var loc = locations.GetValueOrDefault(o.LocationId);
            items.Add(new CalendarItem($"po-{o.Id}", "ExpectedReception", o.Id, o.Code, $"Recepción esperada {o.Code} · {suppliers.GetValueOrDefault(o.SupplierId, "Proveedor")}",
                "Recepción esperada", "compras", o.ExpectedOn!.Value, new TimeOnly(9, 0), new TimeOnly(10, 0), false, null, loc?.Responsible ?? "—", [], [], null, null,
                loc?.Name, null, null, null, loc?.BranchId, loc is null ? null : branches.GetValueOrDefault(loc.BranchId), o.Status.ToString(), true, false, false, null));
        }
        foreach (var r in receptions)
        {
            var local = r.ReceivedAt.ToOffset(TimeSpan.FromHours(-5));
            var po = poById.GetValueOrDefault(r.PurchaseOrderId);
            var loc = locations.GetValueOrDefault(r.LocationId);
            var start = TimeOnly.FromDateTime(local.DateTime);
            items.Add(new CalendarItem($"rc-{r.Id}", "Reception", r.PurchaseOrderId, r.Code,
                $"Ingreso real {po?.Code} · {(po is null ? "" : suppliers.GetValueOrDefault(po.SupplierId, "Proveedor"))}", "Ingreso de productos", "compras",
                DateOnly.FromDateTime(local.DateTime), start, start.AddMinutes(30) < start ? new TimeOnly(23, 59) : start.AddMinutes(30), false, r.ReceivedByUserId,
                Name(r.ReceivedByUserId), [], [], null, null, loc?.Name, null, null, null, loc?.BranchId, loc is null ? null : branches.GetValueOrDefault(loc.BranchId),
                "Done", true, false, false, r.Document));
        }
        foreach (var s in pickups)
        {
            var readyOn = DateOnly.FromDateTime(s.SoldAt.ToOffset(TimeSpan.FromHours(-5)).DateTime);
            var day = s.PickupOn is { } p && p >= today ? p : readyOn < today ? today : readyOn;
            if (day < from || day > to) continue;
            var loc = locations.GetValueOrDefault(s.LocationId);
            items.Add(new CalendarItem($"s-{s.Id}", "SalePickup", s.Id, s.Invoice,
                $"Retiro pendiente: {customers.GetValueOrDefault(s.CustomerId, "Cliente")} (lista desde {readyOn:dd/MM})", "Producto vendido pendiente de retiro",
                "ventas", day, new TimeOnly(10, 0), new TimeOnly(10, 30), false, s.SoldByUserId, Name(s.SoldByUserId), [], [], s.CustomerId,
                customers.GetValueOrDefault(s.CustomerId), loc?.Name, null, null, null, loc?.BranchId, loc is null ? null : branches.GetValueOrDefault(loc.BranchId),
                "Pending", true, false, false, null));
        }
        foreach (var o in ready)
        {
            var readyOn = DateOnly.FromDateTime((o.ReadyAt ?? DateTimeOffset.UtcNow).ToOffset(TimeSpan.FromHours(-5)).DateTime);
            var day = readyOn < today ? today : readyOn;
            if (day < from || day > to) continue;
            items.Add(new CalendarItem($"st-{o.Id}", "ServiceReady", o.Id, o.Code,
                $"Equipo listo: {o.Code} · {customers.GetValueOrDefault(o.CustomerId, "Cliente")} (desde {readyOn:dd/MM})", "Equipo listo para retirar", "servicio",
                day, new TimeOnly(9, 0), new TimeOnly(9, 30), false, o.TechnicianUserId, Name(o.TechnicianUserId), [], [], o.CustomerId,
                customers.GetValueOrDefault(o.CustomerId), null, null, null, null, o.BranchId, o.BranchId is { } b ? branches.GetValueOrDefault(b) : null,
                "Pending", true, false, false, $"{o.DeviceType} {o.Brand} {o.Model}".Trim()));
        }
        // Celebraciones: cumpleaños del personal activo y aniversario de la empresa (informativas, no bloquean la agenda).
        var memberIds = await db.Memberships.Where(m => m.Status == MembershipStatus.Active).Select(m => m.UserId).ToListAsync(ct);
        var birthdays = (await users.GetAsync(memberIds, ct)).Values.Where(u => u.BirthDate is not null).ToList();
        var founded = await db.Companies.Select(c => c.FoundedOn).FirstOrDefaultAsync(ct);
        var companyName = await db.Companies.Select(c => c.Name).FirstOrDefaultAsync(ct) ?? "la empresa";
        for (var year = from.Year; year <= to.Year; year++)
        {
            foreach (var u in birthdays)
            {
                var day = CelebrationDates.OnYear(u.BirthDate!.Value, year);
                if (day < from || day > to) continue;
                items.Add(new CalendarItem($"bd-{u.Id}-{year}", "Birthday", u.Id, "", $"Cumpleaños de {u.FullName}", "Cumpleaños", "celebraciones", day,
                    TimeOnly.MinValue, new TimeOnly(23, 59), true, u.Id, u.FullName, [], [], null, null, null, null, null, null, null, null, "Scheduled",
                    true, false, false, null));
            }
            if (founded is { } f && year > f.Year)
            {
                var day = CelebrationDates.OnYear(f, year);
                if (day >= from && day <= to)
                    items.Add(new CalendarItem($"an-{year}", "CompanyAnniversary", null, "", $"Aniversario de {companyName} ({year - f.Year} años)",
                        "Aniversario de la empresa", "celebraciones", day, TimeOnly.MinValue, new TimeOnly(23, 59), true, null, companyName, [], [], null, null,
                        null, null, null, null, null, null, "Scheduled", true, false, false, $"Fundada el {f:dd/MM/yyyy}."));
            }
        }
        foreach (var h in EcuadorHolidays.Between(from, to))
        {
            items.Add(new CalendarItem($"nh-{h.Date:yyyyMMdd}-{h.Name}", "NationalHoliday", null, "", h.Name, "Feriado nacional", "festivo", h.Date,
                TimeOnly.MinValue, new TimeOnly(23, 59), true, null, "Ecuador", [], [], null, null, null, null, null, null, null, null, "Scheduled",
                false, true, false, h.MovedFrom is { } m ? $"Feriado del {m:dd/MM} trasladado según el Código del Trabajo." : "Feriado nacional de descanso obligatorio."));
        }
        return [.. items.OrderBy(i => i.Date).ThenBy(i => i.AllDay ? 0 : 1).ThenBy(i => i.Start)];
    }

    /// <summary>Lo que ve cada persona: los gerentes y supervisores todo; el resto, lo suyo, lo de toda la empresa y lo de sus módulos.</summary>
    public static bool Visible(ICurrentUser user, CalendarItem i)
    {
        if (SeesAll(user) || i.Blocks || i.Kind is "Birthday" or "CompanyAnniversary") return true;
        if (user.UserId is { } me && (i.ResponsibleId == me || i.Participants.Any(p => p.Id == me))) return true;
        return i.Kind switch
        {
            "Visit" => Can(user, Module.Visits),
            "ExpectedReception" or "Reception" => Can(user, Module.Purchases) || Can(user, Module.Inventory),
            "SalePickup" => Can(user, Module.Sales),
            "ServiceReady" => Can(user, Module.Service),
            _ => false,
        };
    }

    public static IReadOnlyList<CalendarConflict> Conflicts(IEnumerable<CalendarItem> items, DateOnly date, TimeOnly start, TimeOnly end, bool allDay,
        IReadOnlyCollection<Guid> people, string? resource, string? excludeId, IReadOnlyDictionary<Guid, string> names)
    {
        var result = new List<CalendarConflict>();
        foreach (var x in items)
        {
            if (x.Id == excludeId || x.Informative || x.Status is "Cancelled" or "Done" || !Overlaps(date, start, end, allDay, x)) continue;
            var range = x.AllDay ? "todo el día" : $"{x.Start:HH\\:mm}–{x.End:HH\\:mm}";
            if (x.Blocks)
            {
                result.Add(new CalendarConflict(x.Title, x.Date, x.Start, x.End, $"{(x.Area == "festivo" ? "Festivo" : "Evento fijo de empresa")} bloquea {range}"));
                continue;
            }
            var busy = x.Participants.Select(p => p.Id).Concat(x.ResponsibleId is { } r ? [r] : []).ToHashSet();
            var shared = people.Where(busy.Contains).Select(id => names.GetValueOrDefault(id, "Usuario")).ToList();
            if (shared.Count > 0)
                result.Add(new CalendarConflict(x.Title, x.Date, x.Start, x.End,
                    $"{string.Join(", ", shared)} {(shared.Count > 1 ? "tienen" : "tiene")} «{x.Title}» de {x.Start:HH\\:mm} a {x.End:HH\\:mm}"));
            else if (!string.IsNullOrWhiteSpace(resource) && string.Equals(resource, x.Resource, StringComparison.OrdinalIgnoreCase))
                result.Add(new CalendarConflict(x.Title, x.Date, x.Start, x.End, $"{resource} está reservada para «{x.Title}»"));
        }
        return result;
    }

    /// <summary>Hasta tres horarios libres entre 08:00 y 18:00, de lunes a sábado, desde el día pedido.</summary>
    public static IReadOnlyList<CalendarSlot> Suggest(IReadOnlyList<CalendarItem> items, DateOnly date, TimeOnly start, TimeOnly end,
        IReadOnlyCollection<Guid> people, string? resource, string? excludeId, IReadOnlyDictionary<Guid, string> names)
    {
        var minutes = Math.Max(30, (int)(end - start).TotalMinutes);
        var slots = new List<CalendarSlot>();
        for (var d = 0; d < 5 && slots.Count < 3; d++)
        {
            var day = date.AddDays(d);
            if (day.DayOfWeek == DayOfWeek.Sunday) continue;
            for (var s = 8 * 60; s + minutes <= 18 * 60 && slots.Count < 3; s += 30)
            {
                var from = new TimeOnly(s / 60, s % 60);
                var to = from.AddMinutes(minutes);
                if (d == 0 && from == start) continue;
                if (Conflicts(items, day, from, to, false, people, resource, excludeId, names).Count == 0) slots.Add(new CalendarSlot(day, from, to));
            }
        }
        return slots;
    }
}

internal sealed class CalendarHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, ICurrentUser user)
    : IHandler<CalendarQuery, IReadOnlyList<CalendarItem>>
{
    public async Task<Result<IReadOnlyList<CalendarItem>>> Handle(CalendarQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        if (q.To < q.From || q.To.DayNumber - q.From.DayNumber > 62) return Error.Validation("calendar.range", "Elige un rango de hasta dos meses.");
        var items = (await CalendarShared.ItemsAsync(db, users, user, q.From, q.To, ct)).Where(i => CalendarShared.Visible(user, i));
        if (q.PersonId is { } person) items = items.Where(i => i.Blocks || i.ResponsibleId == person || i.Participants.Any(p => p.Id == person));
        if (!string.IsNullOrWhiteSpace(q.Area)) items = items.Where(i => i.Area == q.Area || i.Blocks);
        return Result.Success<IReadOnlyList<CalendarItem>>([.. items]);
    }
}

internal sealed class CheckConflictsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, ICurrentUser user)
    : IHandler<CheckConflictsQuery, ConflictCheck>
{
    public async Task<Result<ConflictCheck>> Handle(CheckConflictsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var items = await CalendarShared.ItemsAsync(db, users, user, q.Date, q.Date.AddDays(6), ct);
        var people = q.Participants.Append(q.ResponsibleId).Distinct().ToList();
        var names = (await users.GetAsync(people, ct)).ToDictionary(x => x.Key, x => x.Value.FullName);
        var exclude = q.ExcludeEventId is { } id ? $"e-{id}" : null;
        var conflicts = CalendarShared.Conflicts(items, q.Date, q.Start, q.End, q.AllDay, people, q.Resource, exclude, names);
        return new ConflictCheck(conflicts,
            conflicts.Count == 0 || q.AllDay ? [] : CalendarShared.Suggest(items, q.Date, q.Start, q.End, people, q.Resource, exclude, names));
    }
}

internal sealed class CalendarOptionsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, ICurrentUser user)
    : IHandler<CalendarOptionsQuery, CalendarOptions>
{
    public async Task<Result<CalendarOptions>> Handle(CalendarOptionsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var members = await db.Memberships.Where(m => m.Status == MembershipStatus.Active).Select(m => m.UserId).ToListAsync(ct);
        var names = await users.GetAsync(members, ct);
        var resources = await db.CalendarEvents.Where(e => e.Resource != null).Select(e => e.Resource!).Distinct().ToListAsync(ct);
        return new CalendarOptions(
            [.. names.Values.OrderBy(u => u.FullName).Select(u => new CalendarPerson(u.Id, u.FullName))],
            await db.Branches.OrderBy(b => b.Name).Select(b => new CalendarPerson(b.Id, b.Name)).ToListAsync(ct),
            await db.Customers.OrderBy(c => c.Name).Select(c => new CalendarPerson(c.Id, c.Name)).ToListAsync(ct),
            [.. resources.Order()], CalendarShared.SeesAll(user));
    }
}

internal sealed class SaveEventValidator : AbstractValidator<SaveEventCommand>
{
    public SaveEventValidator()
    {
        RuleFor(x => x.Title).NotEmpty().WithMessage("Escribe el título del evento.").MaximumLength(160);
        RuleFor(x => x.ResponsibleUserId).NotEmpty().WithMessage("Elige al responsable.");
        RuleFor(x => x.Link).NotEmpty().When(x => x.Type == EventType.VirtualMeeting).WithMessage("Una reunión virtual necesita el enlace.");
        RuleFor(x => x.Link).Must(l => Uri.TryCreate(l, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps)
            .When(x => !string.IsNullOrWhiteSpace(x.Link)).WithMessage("El enlace debe empezar con https://.");
        RuleForEach(x => x.Guests).ChildRules(g => g.RuleFor(x => x.Email).EmailAddress().WithMessage("El correo de un invitado no es válido."));
    }
}

/// <summary>Crea o modifica un evento propio y, si se pide, envía la invitación por correo a participantes e invitados.</summary>
internal sealed class SaveEventHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, IUserDirectory users, IEmailSender email, TimeProvider clock)
    : IHandler<SaveEventCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SaveEventCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        if (c.Type is EventType.CompanyEvent or EventType.Holiday && !CalendarShared.SeesAll(user))
            return Error.Forbidden("event.fixed_forbidden", "Solo gerencia y supervisión pueden crear eventos fijos de empresa o festivos.");
        var everyone = c.Participants.Append(c.ResponsibleUserId).Distinct().ToList();
        var active = await db.Memberships.Where(m => everyone.Contains(m.UserId) && m.Status == MembershipStatus.Active).CountAsync(ct);
        if (active != everyone.Count) return Error.Validation("event.people", "Uno de los participantes no es colaborador activo de la empresa.");

        var details = new EventDetails(c.Title, c.Type, c.Date, c.Start, c.End, c.AllDay, c.ResponsibleUserId, c.Participants,
            [.. (c.Guests ?? []).Select(g => (g.Name, g.Email))], c.BranchId, c.CustomerId, c.Resource, c.Platform, c.Link, c.PlaceAddress, c.PlaceCity,
            c.PlaceReference, c.Notes);
        CalendarEvent target;
        if (c.Id is { } id)
        {
            var existing = await db.CalendarEvents.Include(e => e.Participants).Include(e => e.Guests).FirstOrDefaultAsync(e => e.Id == id, ct);
            if (existing is null) return Error.NotFound("event.not_found", "No encontramos el evento.");
            if (existing.BlocksEveryone && !CalendarShared.SeesAll(user))
                return Error.Forbidden("event.fixed_forbidden", "Solo gerencia y supervisión pueden modificar eventos fijos.");
            if (DateRules.Check(DateField.Agenda, c.Date, clock, existing.Date) is { } dateError) return dateError;
            var updated = existing.Update(details);
            if (updated.IsFailure) return updated.Error!;
            target = existing;
        }
        else
        {
            if (DateRules.Check(DateField.Agenda, c.Date, clock) is { } newDateError) return newDateError;
            var number = (await db.CalendarEvents.MaxAsync(e => (int?)e.Number, ct) ?? 0) + 1;
            var created = CalendarEvent.Create(companyId, number, details);
            if (created.IsFailure) return created.Error!;
            target = created.Value;
            db.CalendarEvents.Add(target);
        }
        await db.SaveChangesAsync(ct);
        if (c.Notify) await InviteAsync(target, everyone, companyId, ct);
        return target.Id;
    }

    private async Task InviteAsync(CalendarEvent e, IReadOnlyList<Guid> people, Guid companyId, CancellationToken ct)
    {
        var company = await db.Companies.FirstAsync(x => x.Id == companyId, ct);
        var directory = await users.GetAsync(people, ct);
        var when = e.AllDay
            ? e.Date.ToString("dddd dd/MM/yyyy", new CultureInfo("es-EC")) + " · todo el día"
            : $"{e.Date.ToString("dddd dd/MM/yyyy", new CultureInfo("es-EC"))} · {e.Start:HH\\:mm} a {e.End:HH\\:mm}";
        var details = new List<EmailDetail> { new("Cuándo", when), new("Tipo", CalendarShared.TypeLabel(e.Type)) };
        if (e.PlaceAddress is not null) details.Add(new EmailDetail("Lugar", string.Join(", ", new[] { e.PlaceAddress, e.PlaceCity, e.PlaceReference }.Where(x => x is not null))));
        if (e.Resource is not null) details.Add(new EmailDetail("Sala o recurso", e.Resource));
        if (e.Platform is not null) details.Add(new EmailDetail("Plataforma", e.Platform));
        var organizer = directory.GetValueOrDefault(e.ResponsibleUserId)?.FullName ?? company.Name;
        details.Add(new EmailDetail("Organiza", organizer));
        var recipients = directory.Values.Select(u => (u.FullName, u.Email)).Concat(e.Guests.Select(g => (g.Name, g.Email)));
        foreach (var (name, to) in recipients.Where(r => !string.IsNullOrWhiteSpace(r.Item2)))
        {
            await email.SendAsync(new EmailMessage(to, $"Invitación: {e.Title}", e.Title,
                [$"{organizer} te invita a «{e.Title}».", e.Notes ?? "Revisa los detalles y agrega el evento a tu agenda."])
            {
                Preheader = when,
                Greeting = $"Hola, {name}:",
                ActionText = e.Link is null ? null : "Unirme a la reunión",
                ActionUrl = e.Link,
                Details = details,
                Brand = new EmailBrand(company.Name, company.LogoInitials, company.LogoBackground),
                Footnote = "Si no puedes asistir, avisa a quien organiza.",
            }, ct);
        }
    }
}

internal sealed class CancelEventHandler(IAppDbContext db, ICurrentUser user) : IHandler<CancelEventCommand, Done>
{
    public async Task<Result<Done>> Handle(CancelEventCommand c, CancellationToken ct)
    {
        var e = await db.CalendarEvents.FirstOrDefaultAsync(x => x.Id == c.EventId, ct);
        if (e is null) return Error.NotFound("event.not_found", "No encontramos el evento.");
        if (e.BlocksEveryone && !CalendarShared.SeesAll(user))
            return Error.Forbidden("event.fixed_forbidden", "Solo gerencia y supervisión pueden cancelar eventos fijos.");
        var cancelled = e.Cancel(c.Reason);
        if (cancelled.IsFailure) return cancelled.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal static class CelebrationDates
{
    /// <summary>La misma fecha en otro año; el 29 de febrero se celebra el 28 en años no bisiestos.</summary>
    public static DateOnly OnYear(DateOnly date, int year) =>
        new(year, date.Month, Math.Min(date.Day, DateTime.DaysInMonth(year, date.Month)));
}
