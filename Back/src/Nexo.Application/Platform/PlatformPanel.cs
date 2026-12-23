using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;
using Nexo.Domain.Support;

namespace Nexo.Application.Platform;

// Contratos del panel del superadministrador (/api/plataforma/panel). Nunca cuenta los espacios de prueba.

/// <summary>Tarifa mensual de cada plan (sección <c>Platform:PlanPrices</c>). Sin tarifa no se calcula ningún ingreso.</summary>
public sealed class PlanPrices
{
    public const string Section = "Platform:PlanPrices";
    public decimal? Basic { get; set; }
    public decimal? Professional { get; set; }
    public decimal? Enterprise { get; set; }

    public decimal? Of(CompanyPlan plan) => plan switch { CompanyPlan.Basic => Basic, CompanyPlan.Enterprise => Enterprise, _ => Professional };
    public bool Complete => Basic is not null && Professional is not null && Enterprise is not null;
}

/// <summary>Periodo del panel en días de Ecuador, ambos incluidos.</summary>
public sealed record PanelRange(string Key, DateOnly From, DateOnly To)
{
    public int Days => To.DayNumber - From.DayNumber + 1;

    public static Result<PanelRange> Parse(string? key, DateOnly? from, DateOnly? to, DateOnly today) => key switch
    {
        "hoy" => new PanelRange(key, today, today),
        null or "" or "7d" => new PanelRange("7d", today.AddDays(-6), today),
        "30d" => new PanelRange(key, today.AddDays(-29), today),
        "12m" => new PanelRange(key, new DateOnly(today.Year, today.Month, 1).AddMonths(-11), today),
        "personalizado" when from is { } f && to is { } t && f <= t && DateRules.Check(DateField.Report, f, today) is null && t <= today => new PanelRange(key, f, t),
        "personalizado" => Error.Validation("panel.rango", "Elige un rango entre el 01/01/2020 y hoy."),
        _ => Error.Validation("panel.rango", "Selecciona un rango válido: hoy, 7d, 30d o 12m."),
    };
}

/// <summary>Valor del periodo, el del periodo anterior y diez puntos para el minigráfico.</summary>
public sealed record PanelKpi(decimal Value, decimal? Previous, IReadOnlyList<decimal> Series);
public sealed record PanelKpis(PanelKpi Companies, PanelKpi? Income, PanelKpi Users, PanelKpi Orders, PanelKpi Support, string SeriesUnit);
public sealed record PanelTotals(int Companies, int CompaniesInUse, int RegisteredUsers, int StaleTickets, double? ResponseHours);
public sealed record PanelMonth(int Year, int Month, decimal Amount, int Companies);
public sealed record PanelPlan(CompanyPlan Plan, int Companies, decimal? Price, decimal? Income);
public sealed record PanelCompany(Guid Id, string Name, CompanyStatus Status, int Orders, int Users);
/// <summary>Acciones por día (0 = lunes) y hora de Ecuador.</summary>
public sealed record PanelHeatmap(int Days, IReadOnlyList<IReadOnlyList<int>> Cells);
public sealed record PanelFunnel(int Created, int Accepted, int FirstCustomer, int FirstOrder, int Weekly, int ExpiredInvitations);
public sealed record PanelTicket(Guid Id, string Code, string Subject, string Company, string Initials, string Color, EstadoTicket Status,
    DateTimeOffset UpdatedAt, bool Unread);

public sealed record PlatformPanel(DateTimeOffset Now, PanelRange Range, PanelTotals Totals, PanelKpis Kpis, IReadOnlyList<PanelMonth> Income,
    IReadOnlyList<PanelPlan> Plans, IReadOnlyList<PanelCompany> Ranking, PanelHeatmap Heatmap, PanelFunnel Funnel,
    IReadOnlyList<PanelTicket> Tickets, IReadOnlyList<AuditItem> Audit);

public sealed record GetPlatformPanelQuery(string? Range, DateOnly? From = null, DateOnly? To = null);

internal sealed class GetPlatformPanelHandler(ISystemDbContext db, IAuditBoard audit, PlanPrices prices, TimeProvider clock)
    : IHandler<GetPlatformPanelQuery, PlatformPanel>
{
    private const int Points = 10;
    private const int HeatmapDays = 30;
    private static readonly TimeSpan Ecuador = TimeSpan.FromHours(-5);

    private static DateTimeOffset StartOf(DateOnly day) => new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), Ecuador).ToUniversalTime();

    public async Task<Result<PlatformPanel>> Handle(GetPlatformPanelQuery query, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.ToOffset(Ecuador).DateTime);
        var parsed = PanelRange.Parse(query.Range, query.From, query.To, today);
        if (parsed.IsFailure) return parsed.Error!;
        var range = parsed.Value;
        var (start, end) = (StartOf(range.From), Earliest(StartOf(range.To.AddDays(1)), now));

        var companies = await db.Companies.AsNoTracking().Where(c => !c.IsTest).ToListAsync(ct);
        var ids = companies.Select(c => c.Id).ToList();
        var current = companies.Where(c => c.Status != CompanyStatus.Archived).ToList();
        var timelines = await TimelinesAsync(companies, ids, ct);
        var windows = Windows(range, end);

        var tickets = await db.Tickets.AsNoTracking().Where(t => ids.Contains(t.CompanyId))
            .Select(t => new { t.CreadoEn, t.PrimeraRespuestaEn, t.ResueltoEn, t.CerradoEn, t.Estado, t.UltimoUsuarioEn, t.UltimoSoporteEn }).ToListAsync(ct);
        decimal OpenAt(DateTimeOffset at) => tickets.Count(t => t.CreadoEn <= at && !((t.ResueltoEn ?? t.CerradoEn) <= at));
        decimal ActiveAt(DateTimeOffset at) => timelines.Values.Count(t => t.ActiveAt(at));

        var orderSeries = new List<decimal>();
        var userSeries = new List<decimal>();
        foreach (var (from, to) in windows)
        {
            orderSeries.Add(await OrdersAsync(ids, from, to, ct));
            userSeries.Add(await UsersAsync(ids, from, to, ct));
        }
        // El periodo anterior dura lo mismo que lo transcurrido de este: «hoy a las 10» se compara con «ayer hasta las 10».
        var (previousFrom, previousTo) = (StartOf(range.From.AddDays(-range.Days)), end.AddDays(-range.Days));
        var income = Income(timelines.Values, today, now);

        var kpis = new PanelKpis(
            new(ActiveAt(end), ActiveAt(start), [.. windows.Select(w => ActiveAt(w.To))]),
            income.Count == 0 ? null : new(income[^1].Amount, income[^2].Amount, [.. income.TakeLast(Points).Select(m => m.Amount)]),
            new(await UsersAsync(ids, start, end, ct), await UsersAsync(ids, previousFrom, previousTo, ct), userSeries),
            new(await OrdersAsync(ids, start, end, ct), await OrdersAsync(ids, previousFrom, previousTo, ct), orderSeries),
            new(OpenAt(end), OpenAt(start), [.. windows.Select(w => OpenAt(w.To))]),
            range.Days > 92 ? "últimos 10 meses" : range.Days == 1 ? "últimos 10 días" : range.Days == 7 ? "últimas 10 semanas" : $"últimos 10 periodos de {range.Days} días");

        var answered = tickets.Where(t => t.CreadoEn >= start && t.CreadoEn < end && t.PrimeraRespuestaEn != null)
            .Select(t => (t.PrimeraRespuestaEn!.Value - t.CreadoEn).TotalHours).ToList();
        var totals = new PanelTotals(current.Count, (await ActiveCompaniesAsync(ids, start, end, ct)).Count,
            await db.Memberships.Where(m => ids.Contains(m.CompanyId) && m.Status == MembershipStatus.Active).Select(m => m.UserId).Distinct().CountAsync(ct),
            tickets.Count(t => t.Estado is not (EstadoTicket.Resuelto or EstadoTicket.Cerrado) && t.UltimoUsuarioEn <= now.AddHours(-24)
                && (t.UltimoSoporteEn == null || t.UltimoSoporteEn < t.UltimoUsuarioEn)),
            answered.Count == 0 ? null : Math.Round(answered.Average(), 1));

        var plans = new[] { CompanyPlan.Professional, CompanyPlan.Basic, CompanyPlan.Enterprise }.Select(plan =>
        {
            var count = companies.Count(c => c.Status == CompanyStatus.Active && c.Plan == plan);
            return new PanelPlan(plan, count, prices.Of(plan), prices.Of(plan) * count);
        }).ToList();

        // Lo automático no cuenta como actividad reciente: las tareas y copias taparían lo que hizo cada persona.
        var recent = await audit.ListAsync(new AuditFilter(HideAutomatic: true), null, ct);
        var testIds = await db.Companies.Where(c => c.IsTest).Select(c => c.Id).ToListAsync(ct);
        return new PlatformPanel(now, range, totals, kpis, income, plans, await RankingAsync(companies, start, end, ct),
            await HeatmapAsync(ids, range, end, ct), await FunnelAsync(current, now, ct), await TicketsAsync(ids, companies, ct),
            recent.IsFailure ? [] : [.. recent.Value.Items.Where(i => i.CompanyId is not { } id || !testIds.Contains(id)).Take(5)]);
    }

    private static DateTimeOffset Earliest(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    /// <summary>
    /// Diez periodos seguidos, iguales al elegido, y el último es el que se ve en pantalla. En rangos de más de tres meses
    /// se usan los diez últimos meses, porque diez años de historia no dirían nada.
    /// </summary>
    internal static IReadOnlyList<(DateTimeOffset From, DateTimeOffset To)> Windows(PanelRange range, DateTimeOffset end)
    {
        var month = new DateOnly(range.To.Year, range.To.Month, 1);
        return [.. Enumerable.Range(1 - Points, Points).Select(i => range.Days > 92
            ? (StartOf(month.AddMonths(i)), Earliest(StartOf(month.AddMonths(i + 1)), end))
            : (StartOf(range.From.AddDays(i * range.Days)), Earliest(StartOf(range.To.AddDays(i * range.Days + 1)), end)))];
    }

    private async Task<Dictionary<Guid, CompanyTimeline>> TimelinesAsync(List<Company> companies, List<Guid> ids, CancellationToken ct)
    {
        var events = (await db.AuditLogs.AsNoTracking().Where(a => a.CompanyId != null && ids.Contains(a.CompanyId.Value) && CompanyTimeline.Actions.Contains(a.Action))
            .Select(a => new { CompanyId = a.CompanyId!.Value, Event = new CompanyEvent(a.OccurredAt, a.Action, a.Description, a.Changes) }).ToListAsync(ct))
            .ToLookup(a => a.CompanyId, a => a.Event);
        var joined = await db.Invitations.Where(i => ids.Contains(i.CompanyId) && i.Kind == InvitationKind.Owner && i.AcceptedAt != null)
            .GroupBy(i => i.CompanyId).Select(g => new { g.Key, At = g.Min(i => i.AcceptedAt) }).ToDictionaryAsync(g => g.Key, g => g.At, ct);
        return companies.ToDictionary(c => c.Id, c => new CompanyTimeline(c.Status, c.Plan, c.CreatedAt, joined.GetValueOrDefault(c.Id), events[c.Id]));
    }

    /// <summary>Tarifa actual × empresas activas al cierre de cada mes. No hay cobros registrados todavía: es un estimado.</summary>
    private List<PanelMonth> Income(IEnumerable<CompanyTimeline> timelines, DateOnly today, DateTimeOffset now)
    {
        if (!prices.Complete) return [];
        var month = new DateOnly(today.Year, today.Month, 1);
        var all = timelines.ToList();
        return [.. Enumerable.Range(-11, 12).Select(i => month.AddMonths(i)).Select(first =>
        {
            var close = Earliest(StartOf(first.AddMonths(1)).AddTicks(-1), now);
            var active = all.Select(t => t.At(close)).Where(s => s?.Status == CompanyStatus.Active).ToList();
            return new PanelMonth(first.Year, first.Month, active.Sum(s => prices.Of(s!.Value.Plan) ?? 0), active.Count);
        })];
    }

    private Task<int> OrdersAsync(List<Guid> ids, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        db.ServiceOrders.CountAsync(o => ids.Contains(o.CompanyId) && o.ReceivedAt >= from && o.ReceivedAt < to, ct);

    /// <summary>Rastros de uso de una persona dentro de una empresa: inició o renovó su sesión, entró al espacio o cambió algún dato.</summary>
    private IQueryable<Trace> Traces(List<Guid> ids, DateTimeOffset from, DateTimeOffset to) =>
        db.Sessions.Where(s => s.CompanyId != null && ids.Contains(s.CompanyId.Value) && s.SupportGrantId == null &&
                ((s.CreatedAt >= from && s.CreatedAt < to) || (s.LastRefreshedAt >= from && s.LastRefreshedAt < to)))
            .Select(s => new Trace { UserId = s.UserId, CompanyId = s.CompanyId!.Value })
        .Union(db.Memberships.Where(m => ids.Contains(m.CompanyId) && m.LastAccessAt >= from && m.LastAccessAt < to)
            .Select(m => new Trace { UserId = m.UserId, CompanyId = m.CompanyId }))
        .Union(db.AuditLogs.Where(a => a.Scope == AuditScope.Company && a.UserId != null && a.CompanyId != null && ids.Contains(a.CompanyId.Value) &&
                a.OccurredAt >= from && a.OccurredAt < to && !db.SupportGrants.Any(g => g.PlatformUserId == a.UserId))
            .Select(a => new Trace { UserId = a.UserId!.Value, CompanyId = a.CompanyId!.Value }));

    private sealed class Trace
    {
        public Guid UserId { get; init; }
        public Guid CompanyId { get; init; }
    }

    private Task<int> UsersAsync(List<Guid> ids, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        Traces(ids, from, to).Select(t => t.UserId).Distinct().CountAsync(ct);

    private Task<List<Guid>> ActiveCompaniesAsync(List<Guid> ids, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        Traces(ids, from, to).Select(t => t.CompanyId).Distinct().ToListAsync(ct);

    private async Task<IReadOnlyList<PanelCompany>> RankingAsync(List<Company> companies, DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        var byId = companies.ToDictionary(c => c.Id);
        var ids = byId.Keys.ToList();
        var top = await db.ServiceOrders.Where(o => ids.Contains(o.CompanyId) && o.ReceivedAt >= start && o.ReceivedAt < end)
            .GroupBy(o => o.CompanyId).Select(g => new { g.Key, Count = g.Count() }).OrderByDescending(g => g.Count).ThenBy(g => g.Key).Take(6).ToListAsync(ct);
        var topIds = top.Select(t => t.Key).ToList();
        var users = await db.Memberships.Where(m => topIds.Contains(m.CompanyId) && m.Status == MembershipStatus.Active)
            .GroupBy(m => m.CompanyId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        return [.. top.Select(t => new PanelCompany(t.Key, byId[t.Key].Name, byId[t.Key].Status, t.Count, users.GetValueOrDefault(t.Key)))];
    }

    /// <summary>Con menos de 30 días no se distingue un patrón, así que los rangos cortos miran los últimos 30.</summary>
    private async Task<PanelHeatmap> HeatmapAsync(List<Guid> ids, PanelRange range, DateTimeOffset end, CancellationToken ct)
    {
        var days = Math.Max(HeatmapDays, range.Days);
        var from = StartOf(range.To.AddDays(1 - days));
        var slots = await db.AuditLogs.Where(a => a.Scope == AuditScope.Company && a.UserId != null && a.Automatic != true && a.CompanyId != null &&
                ids.Contains(a.CompanyId.Value) && a.OccurredAt >= from && a.OccurredAt < end)
            .Select(a => a.OccurredAt.AddHours(-5)).GroupBy(at => new { at.DayOfWeek, at.Hour })
            .Select(g => new { g.Key.DayOfWeek, g.Key.Hour, Count = g.Count() }).ToListAsync(ct);
        var cells = Enumerable.Range(0, 7).Select(_ => new int[24]).ToArray();
        foreach (var slot in slots) cells[((int)slot.DayOfWeek + 6) % 7][slot.Hour] = slot.Count;
        return new PanelHeatmap(days, cells);
    }

    /// <summary>Cada paso exige los anteriores, así que nunca crece.</summary>
    private async Task<PanelFunnel> FunnelAsync(List<Company> companies, DateTimeOffset now, CancellationToken ct)
    {
        var ids = companies.Select(c => c.Id).ToList();
        // Las empresas dadas de alta con su propietario ya dentro no tienen invitación, pero su propietario sí entró.
        var accepted = (await db.Invitations.Where(i => ids.Contains(i.CompanyId) && i.Kind == InvitationKind.Owner && i.Status == InvitationStatus.Accepted).Select(i => i.CompanyId)
            .Union(db.Memberships.Where(m => ids.Contains(m.CompanyId) && m.Role == CompanyRole.CompanyOwner).Select(m => m.CompanyId)).ToListAsync(ct)).ToHashSet();
        var customers = (await db.Customers.Where(c => ids.Contains(c.CompanyId)).Select(c => c.CompanyId).Distinct().ToListAsync(ct)).Where(accepted.Contains).ToHashSet();
        var orders = (await db.ServiceOrders.Where(o => ids.Contains(o.CompanyId)).Select(o => o.CompanyId).Distinct().ToListAsync(ct)).Where(customers.Contains).ToHashSet();
        var weekly = (await ActiveCompaniesAsync(ids, now.AddDays(-7), now.AddMinutes(1), ct)).Count(orders.Contains);
        var expired = await db.Invitations.Where(i => ids.Contains(i.CompanyId) && i.Kind == InvitationKind.Owner &&
                (i.Status == InvitationStatus.Expired || (i.Status == InvitationStatus.Pending && i.ExpiresAt <= now)) &&
                !db.Invitations.Any(o => o.CompanyId == i.CompanyId && o.Kind == InvitationKind.Owner && o.SentAt > i.SentAt))
            .Select(i => i.CompanyId).Distinct().ToListAsync(ct);
        return new PanelFunnel(ids.Count, accepted.Count, customers.Count, orders.Count, weekly, expired.Count(id => !accepted.Contains(id)));
    }

    private async Task<IReadOnlyList<PanelTicket>> TicketsAsync(List<Guid> ids, List<Company> companies, CancellationToken ct)
    {
        var byId = companies.ToDictionary(c => c.Id);
        var rows = await db.Tickets.AsNoTracking().Where(t => ids.Contains(t.CompanyId) && t.Estado != EstadoTicket.Resuelto && t.Estado != EstadoTicket.Cerrado)
            .OrderByDescending(t => t.ActualizadoEn).Take(4).ToListAsync(ct);
        return [.. rows.Select(t => new PanelTicket(t.Id, Ticket.Formatear(t.Numero), t.Asunto, byId[t.CompanyId].Name, byId[t.CompanyId].LogoInitials,
            byId[t.CompanyId].LogoBackground, t.Estado, t.ActualizadoEn, t.SoporteLeidoEn == null || t.SoporteLeidoEn < t.UltimoUsuarioEn))];
    }
}
