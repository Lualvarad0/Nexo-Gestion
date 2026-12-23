using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Purchasing;
using Nexo.Domain.Common;
using Nexo.Domain.Customers;
using Nexo.Domain.Identity;
using Nexo.Domain.Visits;

namespace Nexo.Application.Visits;

public sealed record VisitNoteDto(string Text, DateTimeOffset At, string By);

public sealed record VisitAttachmentDto(string FileName, DateTimeOffset At, string By);

public sealed record VisitDto(
    Guid Id, string Code, Guid CustomerId, string Customer, string? CustomerPhone, string? ContactName, string Address, string City, string Province,
    string Reason, Guid AssignedUserId, string Assigned, DateOnly Date, TimeOnly Time, VisitStatus Status, DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt, string? Result, string? NextAction, IReadOnlyList<VisitNoteDto> Notes, IReadOnlyList<VisitAttachmentDto> Attachments,
    bool CanAct, string? VisitType);

public sealed record ListVisitsQuery(Guid? AssignedUserId, VisitStatus? Status, string? Province, DateOnly? From, DateOnly? To, bool OpenOnly = false,
    bool WithNextActionOnly = false);

public sealed record GetVisitQuery(Guid Id);

/// <summary>Visitas asignadas a quien consulta: las abiertas desde hoy y las cerradas hoy (vista del celular).</summary>
public sealed record MyVisitsQuery;

public sealed record VisitsSummary(
    int Open, int Done, int RescheduledOrCancelled, int OutsideMainCity, IReadOnlyList<string> OutsideCities, string? MainCity,
    IReadOnlyList<NamedAmount> ByStatus, IReadOnlyList<NamedAmount> ByPerson, IReadOnlyList<NamedAmount> ByProvince,
    IReadOnlyList<NamedAmount> ByMonth, IReadOnlyList<VisitDto> Upcoming);

public sealed record VisitsSummaryQuery(Guid? AssignedUserId, string? Province);

public sealed record VisitCustomer(Guid Id, string Name, string IdNumber, string? Address, string? City, string? Phone);

public sealed record VisitPerson(Guid Id, string Name, CompanyRole Role);

public sealed record VisitPlace(Guid Id, string Name, string? Address, string? City);

public sealed record VisitOptions(IReadOnlyList<VisitCustomer> Customers, IReadOnlyList<VisitPerson> People, IReadOnlyList<string> Provinces, IReadOnlyList<VisitPlace> Places);

public sealed record VisitOptionsQuery;

public sealed record CreateVisitCommand(Guid CustomerId, string? Address, string? City, string? Province, string Reason, Guid AssignedUserId,
    DateOnly Date, TimeOnly Time, string? VisitType = null, string? PlaceType = null, Guid? BranchId = null);

public sealed record StartVisitCommand(Guid VisitId);

public sealed record SaveVisitProgressCommand(string? Result, string? NextAction, string? Note)
{
    public Guid VisitId { get; init; }
}

public sealed record CompleteVisitCommand(string Result, string? NextAction, string? Note)
{
    public Guid VisitId { get; init; }
}

public sealed record RescheduleVisitCommand(DateOnly Date, TimeOnly Time, string? Reason)
{
    public Guid VisitId { get; init; }
}

public sealed record CancelVisitCommand(string Reason)
{
    public Guid VisitId { get; init; }
}

public sealed record AddVisitAttachmentCommand(string FileName)
{
    public Guid VisitId { get; init; }
}

/// <summary>Crea un seguimiento comercial del cliente a partir de la visita (aparece en Clientes → Seguimientos).</summary>
public sealed record CreateVisitFollowUpCommand(string Description, DateOnly DueOn, Guid? ResponsibleId)
{
    public Guid VisitId { get; init; }
}

public static class EcuadorProvinces
{
    public static readonly IReadOnlyList<string> All =
    [
        "Azuay", "Bolívar", "Cañar", "Carchi", "Chimborazo", "Cotopaxi", "El Oro", "Esmeraldas", "Galápagos", "Guayas", "Imbabura", "Loja",
        "Los Ríos", "Manabí", "Morona Santiago", "Napo", "Orellana", "Pastaza", "Pichincha", "Santa Elena", "Santo Domingo de los Tsáchilas",
        "Sucumbíos", "Tungurahua", "Zamora Chinchipe",
    ];

    private static readonly Dictionary<string, string> ByCity = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Guayaquil"] = "Guayas", ["Daule"] = "Guayas", ["Samborondón"] = "Guayas", ["Durán"] = "Guayas", ["Milagro"] = "Guayas",
        ["Quito"] = "Pichincha", ["Cumbayá"] = "Pichincha", ["Sangolquí"] = "Pichincha", ["Cuenca"] = "Azuay", ["Ambato"] = "Tungurahua",
        ["Manta"] = "Manabí", ["Portoviejo"] = "Manabí", ["Machala"] = "El Oro", ["Loja"] = "Loja", ["Riobamba"] = "Chimborazo",
        ["Ibarra"] = "Imbabura", ["Esmeraldas"] = "Esmeraldas", ["Salinas"] = "Santa Elena", ["Santa Elena"] = "Santa Elena", ["Babahoyo"] = "Los Ríos",
    };

    public static string? ForCity(string? city) => city is not null && ByCity.TryGetValue(city.Trim(), out var p) ? p : null;
}

internal static class VisitShared
{
    public static Error NotFound => Error.NotFound("visit.not_found", "No encontramos la visita.");

    public static Error NotYours => Error.Forbidden("visit.not_assigned", "Solo la persona asignada o un supervisor pueden actualizar esta visita.");

    public static IQueryable<Visit> WithDetails(this IQueryable<Visit> q) => q.Include(v => v.Notes).Include(v => v.Attachments);

    public static Task<Visit?> LoadAsync(IAppDbContext db, Guid id, CancellationToken ct) => db.Visits.WithDetails().FirstOrDefaultAsync(v => v.Id == id, ct);

    public static DateOnly Today(TimeProvider clock) => LocalDay(clock.GetUtcNow());

    public static DateOnly LocalDay(DateTimeOffset at) => DateOnly.FromDateTime(at.ToOffset(TimeSpan.FromHours(-5)).DateTime);

    /// <summary>La persona asignada actúa sobre su visita; el resto necesita «Editar» en Visitas.</summary>
    public static bool CanAct(ICurrentUser user, Visit v) =>
        user.UserId == v.AssignedUserId || (user.HasPermission(Module.Visits, PermissionAction.Edit));

    public static string Spanish(VisitStatus s) => s switch
    {
        VisitStatus.Pending => "Pendiente",
        VisitStatus.Started => "Iniciada",
        VisitStatus.Traveling => "En camino",
        VisitStatus.Done => "Realizada",
        VisitStatus.Rescheduled => "Reprogramada",
        _ => "Cancelada",
    };

    public static async Task<IReadOnlyList<VisitDto>> ToDtosAsync(IAppDbContext db, IUserDirectory users, ICurrentUser user, IReadOnlyList<Visit> visits,
        CancellationToken ct)
    {
        var customerIds = visits.Select(v => v.CustomerId).Distinct().ToList();
        var customers = await db.Customers.IgnoreQueryFilters(["SoftDelete"]).Where(c => customerIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => new { c.Name, c.Phone, c.ContactName }, ct);
        var people = await users.GetAsync(visits.Select(v => v.AssignedUserId)
            .Concat(visits.SelectMany(v => v.Notes.Select(n => n.ByUserId)))
            .Concat(visits.SelectMany(v => v.Attachments.Select(a => a.ByUserId))), ct);
        string Person(Guid id) => people.TryGetValue(id, out var u) ? u.FullName : "Usuario";
        return [.. visits.Select(v =>
        {
            var c = customers.GetValueOrDefault(v.CustomerId);
            return new VisitDto(v.Id, v.Code, v.CustomerId, c?.Name ?? "Cliente", c?.Phone, c?.ContactName, v.Address, v.City, v.Province, v.Reason,
                v.AssignedUserId, Person(v.AssignedUserId), v.Date, v.Time, v.Status, v.StartedAt, v.CompletedAt, v.Result, v.NextAction,
                [.. v.Notes.OrderBy(n => n.At).Select(n => new VisitNoteDto(n.Text, n.At, Person(n.ByUserId)))],
                [.. v.Attachments.OrderBy(a => a.At).Select(a => new VisitAttachmentDto(a.FileName, a.At, Person(a.ByUserId)))],
                CanAct(user, v), v.VisitType);
        })];
    }
}

internal sealed class ListVisitsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, ICurrentUser user)
    : IHandler<ListVisitsQuery, IReadOnlyList<VisitDto>>
{
    public async Task<Result<IReadOnlyList<VisitDto>>> Handle(ListVisitsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var query = db.Visits.AsNoTracking().WithDetails().AsQueryable();
        if (q.AssignedUserId is { } person) query = query.Where(v => v.AssignedUserId == person);
        if (q.Status is { } status) query = query.Where(v => v.Status == status);
        if (!string.IsNullOrWhiteSpace(q.Province)) query = query.Where(v => v.Province == q.Province);
        if (q.From is { } from) query = query.Where(v => v.Date >= from);
        if (q.To is { } to) query = query.Where(v => v.Date <= to);
        if (q.OpenOnly) query = query.Where(v => v.Status == VisitStatus.Pending || v.Status == VisitStatus.Started || v.Status == VisitStatus.Traveling || v.Status == VisitStatus.Rescheduled);
        if (q.WithNextActionOnly) query = query.Where(v => v.NextAction != null);
        var visits = await query.OrderBy(v => v.Date).ThenBy(v => v.Time).Take(500).ToListAsync(ct);
        return Result.Success(await VisitShared.ToDtosAsync(db, users, user, visits, ct));
    }
}

internal sealed class GetVisitHandler(IAppDbContext db, IUserDirectory users, ICurrentUser user) : IHandler<GetVisitQuery, VisitDto>
{
    public async Task<Result<VisitDto>> Handle(GetVisitQuery q, CancellationToken ct)
    {
        var visit = await db.Visits.AsNoTracking().WithDetails().FirstOrDefaultAsync(v => v.Id == q.Id, ct);
        if (visit is null) return VisitShared.NotFound;
        var canView = VisitShared.CanAct(user, visit) || (user.HasPermission(Module.Visits, PermissionAction.View));
        if (!canView) return VisitShared.NotFound;
        return (await VisitShared.ToDtosAsync(db, users, user, [visit], ct))[0];
    }
}

internal sealed class MyVisitsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, ICurrentUser user, TimeProvider clock)
    : IHandler<MyVisitsQuery, IReadOnlyList<VisitDto>>
{
    public async Task<Result<IReadOnlyList<VisitDto>>> Handle(MyVisitsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null || user.UserId is not { } me) return Guard.NoCompany;
        var today = VisitShared.Today(clock);
        var visits = await db.Visits.AsNoTracking().WithDetails()
            .Where(v => v.AssignedUserId == me &&
                        (((v.Status == VisitStatus.Pending || v.Status == VisitStatus.Started || v.Status == VisitStatus.Traveling || v.Status == VisitStatus.Rescheduled)) || v.Date == today))
            .OrderBy(v => v.Date).ThenBy(v => v.Time).ToListAsync(ct);
        return Result.Success(await VisitShared.ToDtosAsync(db, users, user, visits, ct));
    }
}

internal sealed class VisitsSummaryHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, ICurrentUser user, TimeProvider clock)
    : IHandler<VisitsSummaryQuery, VisitsSummary>
{
    public async Task<Result<VisitsSummary>> Handle(VisitsSummaryQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        var query = db.Visits.AsNoTracking().WithDetails().AsQueryable();
        if (q.AssignedUserId is { } person) query = query.Where(v => v.AssignedUserId == person);
        if (!string.IsNullOrWhiteSpace(q.Province)) query = query.Where(v => v.Province == q.Province);
        var visits = await query.ToListAsync(ct);
        var mainCity = await db.Companies.Where(c => c.Id == companyId).Select(c => c.City).FirstOrDefaultAsync(ct);
        var today = VisitShared.Today(clock);
        var outside = visits.Where(v => mainCity is not null && !string.Equals(v.City, mainCity, StringComparison.OrdinalIgnoreCase)).ToList();
        var people = await users.GetAsync(visits.Select(v => v.AssignedUserId), ct);
        var upcoming = visits.Where(v => v.IsOpen && v.Date >= today).OrderBy(v => v.Date).ThenBy(v => v.Time).Take(6).ToList();
        return new VisitsSummary(
            visits.Count(v => v.Status is VisitStatus.Pending or VisitStatus.Started or VisitStatus.Traveling),
            visits.Count(v => v.Status == VisitStatus.Done),
            visits.Count(v => v.Status is VisitStatus.Rescheduled or VisitStatus.Cancelled),
            outside.Count, [.. outside.Select(v => v.City).Distinct().Order()], mainCity,
            [.. Enum.GetValues<VisitStatus>().Select(s => new NamedAmount(s.ToString(), visits.Count(v => v.Status == s)))],
            [.. visits.GroupBy(v => v.AssignedUserId).Select(g => new NamedAmount(people.TryGetValue(g.Key, out var u) ? u.FullName : "Usuario", g.Count()))
                .OrderByDescending(x => x.Value)],
            [.. visits.GroupBy(v => v.Province).Select(g => new NamedAmount(g.Key, g.Count())).OrderByDescending(x => x.Value)],
            [.. Enumerable.Range(0, 6).Select(i => today.AddMonths(i - 5))
                .Select(d => new NamedAmount($"{d.Year}-{d.Month:D2}", visits.Count(v => v.Date.Year == d.Year && v.Date.Month == d.Month)))],
            await VisitShared.ToDtosAsync(db, users, user, upcoming, ct));
    }
}

internal sealed class VisitOptionsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users) : IHandler<VisitOptionsQuery, VisitOptions>
{
    private static readonly CompanyRole[] Assignable =
        [CompanyRole.FieldStaff, CompanyRole.Technician, CompanyRole.Supervisor, CompanyRole.Sales, CompanyRole.GeneralManager];

    public async Task<Result<VisitOptions>> Handle(VisitOptionsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var customers = await db.Customers.OrderBy(c => c.Name)
            .Select(c => new VisitCustomer(c.Id, c.Name, c.IdNumber, c.Address, c.City, c.Phone)).ToListAsync(ct);
        var members = await db.Memberships.Where(m => m.Status == MembershipStatus.Active && Assignable.Contains(m.Role))
            .Select(m => new { m.UserId, m.Role }).ToListAsync(ct);
        var names = await users.GetAsync(members.Select(m => m.UserId), ct);
        return new VisitOptions(customers,
            [.. members.Where(m => names.ContainsKey(m.UserId)).Select(m => new VisitPerson(m.UserId, names[m.UserId].FullName, m.Role)).OrderBy(p => p.Name)],
            EcuadorProvinces.All, await db.Branches.Where(b => b.IsActive).OrderBy(b => b.Name)
                .Select(b => new VisitPlace(b.Id, b.Name, b.Address, b.City)).ToListAsync(ct));
    }
}

internal sealed class CreateVisitValidator : AbstractValidator<CreateVisitCommand>
{
    public CreateVisitValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty().WithMessage("Elige el cliente.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Escribe el motivo de la visita.").MaximumLength(300);
        RuleFor(x => x.AssignedUserId).NotEmpty().WithMessage("Elige a quién se asigna.");
        RuleFor(x => x.Address).MaximumLength(200);
        RuleFor(x => x.City).MaximumLength(80);
        RuleFor(x => x.VisitType).MaximumLength(60);
        RuleFor(x => x.PlaceType).Must(v => v is null or "Customer" or "Branch" or "Other");
    }
}

internal sealed class CreateVisitHandler(IAppDbContext db, ITenantContext tenant, TimeProvider clock) : IHandler<CreateVisitCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateVisitCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        var customer = await db.Customers.FirstOrDefaultAsync(x => x.Id == c.CustomerId, ct);
        if (customer is null) return Error.NotFound("customer.not_found", "No encontramos el cliente.");
        if (!await db.Memberships.AnyAsync(m => m.UserId == c.AssignedUserId && m.Status == MembershipStatus.Active, ct))
            return Error.Validation("visit.assignee", "La persona asignada no es un colaborador activo de la empresa.");
        var branch = c.PlaceType == "Branch"
            ? await db.Branches.SingleOrDefaultAsync(b => b.Id == c.BranchId && b.IsActive, ct)
            : null;
        if (c.PlaceType == "Branch" && branch is null)
            return Error.Validation("visit.branch", "Selecciona una sucursal activa.");
        var address = !string.IsNullOrWhiteSpace(c.Address) ? c.Address
            : c.PlaceType == "Branch" ? branch?.Address ?? ""
            : c.PlaceType == "Other" ? "" : customer.Address ?? "";
        if (c.PlaceType is not null && string.IsNullOrWhiteSpace(address))
            return Error.Validation("visit.address", "Escribe la dirección del lugar de la visita.");
        var city = !string.IsNullOrWhiteSpace(c.City) ? c.City
            : c.PlaceType == "Branch" ? branch?.City ?? ""
            : c.PlaceType == "Other" ? "" : customer.City ?? "";
        var province = string.IsNullOrWhiteSpace(c.Province) ? EcuadorProvinces.ForCity(city) ?? "" : c.Province;
        var number = (await db.Visits.MaxAsync(v => (int?)v.Number, ct) ?? 0) + 1;
        var created = Visit.Create(companyId, number, customer.Id, address, city, province,
            c.Reason, c.AssignedUserId, c.Date, c.Time, c.VisitType);
        if (created.IsFailure) return created.Error!;
        if (DateRules.Check(DateField.Visit, c.Date, clock) is { } dateError) return dateError;
        db.Visits.Add(created.Value);
        await db.SaveChangesAsync(ct);
        return created.Value.Id;
    }
}

/// <summary>Base de los comandos que actualizan una visita: carga, verifica quién actúa y guarda.</summary>
internal abstract class VisitCommandHandler<TCommand>(IAppDbContext db, ICurrentUser user, TimeProvider clock) : IHandler<TCommand, Done>
{
    protected abstract Guid VisitId(TCommand command);

    protected abstract Result Apply(Visit visit, TCommand command, DateTimeOffset now, Guid by);

    public async Task<Result<Done>> Handle(TCommand c, CancellationToken ct)
    {
        var visit = await VisitShared.LoadAsync(db, VisitId(c), ct);
        if (visit is null) return VisitShared.NotFound;
        if (!VisitShared.CanAct(user, visit)) return VisitShared.NotYours;
        var applied = Apply(visit, c, clock.GetUtcNow(), user.UserId!.Value);
        if (applied.IsFailure) return applied.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class StartVisitHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock) : VisitCommandHandler<StartVisitCommand>(db, user, clock)
{
    protected override Guid VisitId(StartVisitCommand c) => c.VisitId;
    protected override Result Apply(Visit v, StartVisitCommand c, DateTimeOffset now, Guid by) => v.Start(now);
}

internal sealed class SaveVisitProgressHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock)
    : VisitCommandHandler<SaveVisitProgressCommand>(db, user, clock)
{
    protected override Guid VisitId(SaveVisitProgressCommand c) => c.VisitId;
    protected override Result Apply(Visit v, SaveVisitProgressCommand c, DateTimeOffset now, Guid by) => v.SaveProgress(c.Result, c.NextAction, c.Note, now, by);
}

internal sealed class CompleteVisitValidator : AbstractValidator<CompleteVisitCommand>
{
    public CompleteVisitValidator()
    {
        RuleFor(x => x.Result).NotEmpty().WithMessage("Escribe el resultado de la visita.").MaximumLength(1000);
        RuleFor(x => x.NextAction).MaximumLength(300);
        RuleFor(x => x.Note).MaximumLength(1000);
    }
}

internal sealed class CompleteVisitHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock) : VisitCommandHandler<CompleteVisitCommand>(db, user, clock)
{
    protected override Guid VisitId(CompleteVisitCommand c) => c.VisitId;
    protected override Result Apply(Visit v, CompleteVisitCommand c, DateTimeOffset now, Guid by) => v.Complete(c.Result, c.NextAction, c.Note, now, by);
}

internal sealed class RescheduleVisitHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock)
    : VisitCommandHandler<RescheduleVisitCommand>(db, user, clock)
{
    protected override Guid VisitId(RescheduleVisitCommand c) => c.VisitId;
    protected override Result Apply(Visit v, RescheduleVisitCommand c, DateTimeOffset now, Guid by) =>
        DateRules.Check(DateField.Visit, c.Date, VisitShared.LocalDay(now), v.Date) is { } dateError ? dateError : v.Reschedule(c.Date, c.Time, c.Reason, now, by);
}

internal sealed class CancelVisitHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock) : VisitCommandHandler<CancelVisitCommand>(db, user, clock)
{
    protected override Guid VisitId(CancelVisitCommand c) => c.VisitId;
    protected override Result Apply(Visit v, CancelVisitCommand c, DateTimeOffset now, Guid by) => v.Cancel(c.Reason, now, by);
}

internal sealed class AddVisitAttachmentHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock)
    : VisitCommandHandler<AddVisitAttachmentCommand>(db, user, clock)
{
    protected override Guid VisitId(AddVisitAttachmentCommand c) => c.VisitId;
    protected override Result Apply(Visit v, AddVisitAttachmentCommand c, DateTimeOffset now, Guid by) => v.AddAttachment(c.FileName, now, by);
}

internal sealed class CreateVisitFollowUpValidator : AbstractValidator<CreateVisitFollowUpCommand>
{
    public CreateVisitFollowUpValidator() =>
        RuleFor(x => x.Description).NotEmpty().WithMessage("Describe qué hay que hacer.").MaximumLength(300);
}

internal sealed class CreateVisitFollowUpHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, TimeProvider clock) : IHandler<CreateVisitFollowUpCommand, Done>
{
    public async Task<Result<Done>> Handle(CreateVisitFollowUpCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        var visit = await db.Visits.FirstOrDefaultAsync(v => v.Id == c.VisitId, ct);
        if (visit is null) return VisitShared.NotFound;
        if (!VisitShared.CanAct(user, visit)) return VisitShared.NotYours;
        if (DateRules.Check(DateField.Visit, c.DueOn, clock) is { } dateError) return dateError;
        // El número es correlativo por empresa: si otra persona tomó el mismo al mismo tiempo, se reintenta con el siguiente.
        for (var attempt = 0; ; attempt++)
        {
            var number = (await db.FollowUps.MaxAsync(f => (int?)f.Number, ct) ?? 0) + 1;
            var followUp = FollowUp.Create(companyId, number, visit.CustomerId, c.Description, c.ResponsibleId ?? visit.AssignedUserId, c.DueOn,
                $"Visita {visit.Code}");
            db.FollowUps.Add(followUp);
            try
            {
                await db.SaveChangesAsync(ct);
                return new Done();
            }
            catch (DbUpdateException) when (attempt < 2)
            {
                db.FollowUps.Remove(followUp);
            }
        }
    }
}
