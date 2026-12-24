using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Support;

namespace Nexo.Application.Support;

public sealed record FiltroTickets(bool Empresa = false, EstadoTicket? Estado = null, string? Q = null,
    int Pagina = 1, Guid? EmpresaId = null, TipoTicket? Tipo = null, PrioridadTicket? Prioridad = null,
    string? Modulo = null, Guid? AsignadoA = null, bool SinRespuesta = false, string? Indicador = null, bool Recientes = false);
public sealed record ResumenTickets(int Reportados, int Pendientes, int EnRevision, int Resueltos,
    int ResueltosMes, int NoLeidos, bool PuedeVerEmpresa, double? PrimeraRespuestaMinutos, double? ResolucionMinutos);
public sealed record TicketFila(Guid Id, string Codigo, Guid EmpresaId, string? Empresa, Guid UsuarioId, TipoTicket Tipo,
    string Modulo, PrioridadTicket Prioridad, EstadoTicket Estado, string Asunto, string? UltimoMensaje,
    DateTimeOffset ActualizadoEn, DateTimeOffset CreadoEn, bool NoLeido, string? UltimoAutor = null);
public sealed record TicketDetalle(TicketFila Ticket, Guid? AsignadoAId, string? AsignadoA, string Usuario,
    JsonElement? DatosTecnicos, bool PuedeResponder, bool PuedeReabrir, int? Calificacion);
public sealed record AdjuntoDto(Guid Id, string NombreArchivo, string Url, string TipoMime, int TamanoBytes);
public sealed record EntradaTicket(Guid Id, DateTimeOffset CreadoEn, string? Contenido, bool EsSoporte,
    bool EsNotaInterna, bool Leido, TipoEventoTicket? Evento, string? ValorAnterior, string? ValorNuevo,
    Guid? AutorId, IReadOnlyList<AdjuntoDto> Adjuntos);
public sealed record HiloTicket(IReadOnlyList<EntradaTicket> Entradas, string? AntesDe);
public sealed record ArchivoTicket(string Nombre, string Mime, byte[] Bytes);
public sealed record NuevoTicket(TipoTicket Tipo, string Modulo, PrioridadTicket Prioridad, string Asunto,
    string Contenido, string? DatosTecnicos, IReadOnlyList<ArchivoTicket> Adjuntos);
public sealed record CambiosTicket(EstadoTicket? Estado, PrioridadTicket? Prioridad, Guid? AsignadoAId, bool CambiarAsignacion);
public sealed record CalificarTicket(int Calificacion, string? Comentario);
public sealed record DestinoTicket(Guid Id, Guid EmpresaId, Guid UsuarioId);
public sealed record OpcionSoporte(Guid Id, string Nombre);

public interface IAgentesSoporte
{
    Task<IReadOnlyList<OpcionSoporte>> ListarAsync(CancellationToken ct);
}

public sealed class TicketService(IAppDbContext tenantDb, ISystemDbContext systemDb, ITenantContext tenant,
    ICurrentUser user, IUserDirectory users, IAgentesSoporte agents, TimeProvider clock, IFileStore store)
{
    private const int PageSize = 25;
    private const int ThreadSize = 40;
    private static readonly Error Missing = Error.NotFound("ticket.not_found", "No encontramos ese ticket.");
    private static readonly Error Forbidden = Error.Forbidden("ticket.forbidden", "No tienes acceso a este ticket.");
    private static readonly Error StateConflict = Error.Conflict("ticket.state", "El estado actual no permite esta acción.");
    private bool CompanyAccess => user.Role is CompanyRole.CompanyOwner or CompanyRole.CompanyAdmin;
    private bool CanUse(bool admin) => user.UserId is not null && !user.IsSupportSession &&
        (admin ? user.IsPlatformAdmin && tenant.CompanyId is null : tenant.CompanyId is not null);
    private IAppDbContext Context(bool admin) => admin ? systemDb : tenantDb;

    private IQueryable<Ticket> Visible(bool admin, bool company = true)
    {
        if (admin) return systemDb.Tickets;
        var companyId = tenant.CompanyId;
        var userId = user.UserId;
        return tenantDb.Tickets.Where(t => t.CompanyId == companyId && ((company && CompanyAccess) || t.UsuarioId == userId));
    }

    private static bool Unread(Ticket ticket, bool admin, Guid? viewer) => admin
        ? !ticket.SoporteLeidoEn.HasValue || ticket.UltimoUsuarioEn > ticket.SoporteLeidoEn
        : ticket.UsuarioId == viewer && (ticket.Estado == EstadoTicket.EsperandoRespuesta ||
            ticket.UltimoSoporteEn.HasValue && (!ticket.UsuarioLeidoEn.HasValue || ticket.UltimoSoporteEn > ticket.UsuarioLeidoEn));

    private TicketFila Row(Ticket t, bool admin, string? last = null, string? company = null, string? author = null) =>
        new(t.Id, Ticket.Formatear(t.Numero), t.CompanyId, company, t.UsuarioId, t.Tipo, t.Modulo, t.Prioridad,
            t.Estado, t.Asunto, last, t.ActualizadoEn, t.CreadoEn, Unread(t, admin, user.UserId), author);

    public async Task<Result<ResumenTickets>> Summary(bool admin, bool company, CancellationToken ct)
    {
        if (!CanUse(admin)) return Forbidden;
        var rows = Visible(admin, company);
        var now = clock.GetUtcNow();
        var month = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var currentUser = user.UserId;
        var result = await rows.GroupBy(_ => 1).Select(g => new
        {
            Reportados = g.Count(),
            Pendientes = g.Count(t => t.Estado != EstadoTicket.Resuelto && t.Estado != EstadoTicket.Cerrado),
            EnRevision = g.Count(t => t.Estado == EstadoTicket.EnRevision),
            Resueltos = g.Count(t => t.Estado == EstadoTicket.Resuelto || t.Estado == EstadoTicket.Cerrado),
            ResueltosMes = g.Count(t => t.ResueltoEn >= month),
            NoLeidos = admin
                ? g.Count(t => !t.SoporteLeidoEn.HasValue || t.UltimoUsuarioEn > t.SoporteLeidoEn)
                : g.Count(t => t.UsuarioId == currentUser && (t.Estado == EstadoTicket.EsperandoRespuesta ||
                    t.UltimoSoporteEn.HasValue && (!t.UsuarioLeidoEn.HasValue || t.UltimoSoporteEn > t.UsuarioLeidoEn))),
        }).SingleOrDefaultAsync(ct);
        double? first = null;
        double? resolution = null;
        if (admin)
        {
            first = await rows.AverageAsync(t => t.PrimeraRespuestaEn == null ? (double?)null :
                (t.PrimeraRespuestaEn.Value - t.CreadoEn).TotalMinutes, ct);
            resolution = await rows.AverageAsync(t => t.ResueltoEn == null ? (double?)null :
                (t.ResueltoEn.Value - t.CreadoEn).TotalMinutes, ct);
        }
        return new ResumenTickets(result?.Reportados ?? 0, result?.Pendientes ?? 0, result?.EnRevision ?? 0,
            result?.Resueltos ?? 0, result?.ResueltosMes ?? 0, result?.NoLeidos ?? 0, !admin && CompanyAccess, first, resolution);
    }

    public async Task<Result<PagedResult<TicketFila>>> List(bool admin, FiltroTickets filter, CancellationToken ct)
    {
        if (!CanUse(admin)) return Forbidden;
        var query = Visible(admin, filter.Empresa).AsNoTracking();
        var db = Context(admin);
        var page = Math.Clamp(filter.Pagina, 1, 10000);
        if (filter.Estado is { } state) query = query.Where(t => t.Estado == state);
        if (filter.Indicador == "pendientes") query = query.Where(t => t.Estado != EstadoTicket.Resuelto && t.Estado != EstadoTicket.Cerrado);
        if (filter.Indicador == "resueltos") query = query.Where(t => t.Estado == EstadoTicket.Resuelto || t.Estado == EstadoTicket.Cerrado);
        if (filter.Q?.Trim() is { Length: > 0 and <= 180 } text)
        {
            var term = text.ToLowerInvariant();
            var numberText = term.StartsWith("tk-", StringComparison.Ordinal) ? term[3..] : term;
            long? number = long.TryParse(numberText, out var value) ? value : null;
            query = query.Where(t => t.Asunto.ToLower().Contains(term) || t.Numero == number);
        }
        if (admin)
        {
            if (filter.EmpresaId is { } company) query = query.Where(t => t.CompanyId == company);
            if (filter.Tipo is { } type) query = query.Where(t => t.Tipo == type);
            if (filter.Prioridad is { } priority) query = query.Where(t => t.Prioridad == priority);
            if (filter.Modulo?.Trim() is { Length: > 0 } module) query = query.Where(t => t.Modulo == module);
            if (filter.AsignadoA is { } assignee) query = query.Where(t => t.AsignadoAId == assignee);
            if (filter.SinRespuesta)
            {
                var limit = clock.GetUtcNow().AddHours(-24);
                query = query.Where(t => t.UltimoUsuarioEn < limit &&
                    !db.TicketMensajes.Any(m => m.TicketId == t.Id && m.EsSoporte && !m.EsNotaInterna &&
                        m.AutorId != null && m.CreadoEn >= t.UltimoUsuarioEn) &&
                    t.Estado != EstadoTicket.Cerrado && t.Estado != EstadoTicket.Resuelto);
            }
        }

        var total = await query.CountAsync(ct);
        var ordered = admin && filter.Recientes
            ? query.OrderByDescending(t => t.ActualizadoEn).ThenByDescending(t => t.Id)
            : admin
                ? query.OrderByDescending(t => t.Prioridad == PrioridadTicket.Alta)
                    .ThenByDescending(t => t.UltimoSoporteEn == null || t.UltimoUsuarioEn > t.UltimoSoporteEn)
                    .ThenBy(t => t.UltimoUsuarioEn).ThenBy(t => t.Id)
                : query.OrderByDescending(t => t.ActualizadoEn).ThenByDescending(t => t.Id);
        var entries = await ordered.Skip((page - 1) * PageSize).Take(PageSize).Select(t => new
        {
            Ticket = t,
            Preview = db.TicketMensajes.Where(m => m.TicketId == t.Id && !m.EsNotaInterna)
                .OrderByDescending(m => m.CreadoEn).ThenByDescending(m => m.Id).Select(m => m.Contenido).FirstOrDefault(),
            Company = admin ? db.Companies.Where(c => c.Id == t.CompanyId).Select(c => c.Name).FirstOrDefault() : null,
            AuthorId = db.TicketMensajes.Where(m => m.TicketId == t.Id && !m.EsNotaInterna).OrderByDescending(m => m.CreadoEn).ThenByDescending(m => m.Id).Select(m => m.AutorId).FirstOrDefault(),
        }).ToListAsync(ct);
        var authors = await users.GetAsync(entries.Where(e => e.AuthorId.HasValue).Select(e => e.AuthorId!.Value).Distinct(), ct);
        return new PagedResult<TicketFila>(entries.Select(e => Row(e.Ticket, admin, e.Preview, e.Company, e.AuthorId is { } id ? authors.GetValueOrDefault(id)?.FullName : null)).ToArray(), page, PageSize, total);
    }

    public async Task<Result<TicketDetalle>> Detail(Guid id, bool admin, CancellationToken ct)
    {
        if (!CanUse(admin)) return Forbidden;
        var ticket = await Visible(admin).AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null) return Missing;
        var names = await users.GetAsync(ticket.AsignadoAId is { } owner ? [ticket.UsuarioId, owner] : [ticket.UsuarioId], ct);
        var company = await Context(admin).Companies.Where(c => c.Id == ticket.CompanyId).Select(c => c.Name).SingleOrDefaultAsync(ct);
        var canWrite = admin || ticket.UsuarioId == user.UserId;
        return new TicketDetalle(Row(ticket, admin, company: company), ticket.AsignadoAId,
            ticket.AsignadoAId.HasValue ? names.GetValueOrDefault(ticket.AsignadoAId.Value)?.FullName : null,
            names.GetValueOrDefault(ticket.UsuarioId)?.FullName ?? "Usuario",
            ticket.DatosTecnicos is null ? null : JsonSerializer.Deserialize<JsonElement>(ticket.DatosTecnicos),
            canWrite, !admin && canWrite && ticket.PuedeReabrir(clock.GetUtcNow()), ticket.Calificacion);
    }

    public async Task<Result<HiloTicket>> Thread(Guid id, bool admin, string? previous, CancellationToken ct)
    {
        if (!CanUse(admin)) return Forbidden;
        if (!await Visible(admin).AnyAsync(t => t.Id == id, ct)) return Missing;
        var db = Context(admin);
        var messages = db.TicketMensajes.AsNoTracking().Where(m => m.TicketId == id && (admin || !m.EsNotaInterna));
        var events = db.TicketEventos.AsNoTracking().Where(e => e.TicketId == id);
        if (previous is not null)
        {
            var pair = previous.Split('|');
            if (pair.Length != 2 || !DateTimeOffset.TryParseExact(pair[0], "O", CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var date) || !Guid.TryParse(pair[1], out var anchor))
                return Error.Validation("ticket.cursor", "El cursor del hilo no es válido.");
            messages = messages.Where(m => m.CreadoEn < date || m.CreadoEn == date && m.Id.CompareTo(anchor) < 0);
            events = events.Where(e => e.CreadoEn < date || e.CreadoEn == date && e.Id.CompareTo(anchor) < 0);
        }
        var recentMessages = await messages.OrderByDescending(m => m.CreadoEn).ThenByDescending(m => m.Id)
            .Take(ThreadSize + 1).ToListAsync(ct);
        var recentEvents = await events.OrderByDescending(e => e.CreadoEn).ThenByDescending(e => e.Id)
            .Take(ThreadSize + 1).ToListAsync(ct);
        var ticket = await Visible(admin).AsNoTracking().SingleAsync(t => t.Id == id, ct);
        var messageIds = recentMessages.Select(m => m.Id).ToArray();
        var files = await db.TicketAdjuntos.Where(a => messageIds.Contains(a.MensajeId))
            .Select(a => new { a.Id, a.MensajeId, a.NombreArchivo, a.TipoMime, a.TamanoBytes }).ToListAsync(ct);
        var prefix = admin ? "/api/admin/soporte" : "/api/soporte";
        var entries = recentMessages.Select(m => new EntradaTicket(m.Id, m.CreadoEn, m.Contenido, m.EsSoporte,
            m.EsNotaInterna, m.EsSoporte ? ticket.UsuarioLeidoEn >= m.CreadoEn : ticket.SoporteLeidoEn >= m.CreadoEn,
            null, null, null, m.AutorId, files.Where(a => a.MensajeId == m.Id)
                .Select(a => new AdjuntoDto(a.Id, a.NombreArchivo, $"{prefix}/tickets/{id}/adjuntos/{a.Id}", a.TipoMime, a.TamanoBytes)).ToArray()))
            .Concat(recentEvents.Select(e => new EntradaTicket(e.Id, e.CreadoEn, null, false, false, false,
                e.Tipo, e.ValorAnterior, e.ValorNuevo, e.AutorId, [])))
            .OrderByDescending(e => e.CreadoEn).ThenByDescending(e => e.Id).Take(ThreadSize + 1).ToArray();
        var next = entries.Length > ThreadSize ? $"{entries[ThreadSize - 1].CreadoEn:O}|{entries[ThreadSize - 1].Id}" : null;
        return new HiloTicket(entries.Take(ThreadSize).Reverse().ToArray(), next);
    }

    public async Task<Result<ArchivoTicket>> Attachment(Guid ticketId, Guid fileId, bool admin, CancellationToken ct)
    {
        if (!CanUse(admin)) return Forbidden;
        if (!await Visible(admin).AnyAsync(t => t.Id == ticketId, ct)) return Missing;
        var db = Context(admin);
        var file = await (from a in db.TicketAdjuntos
                          join m in db.TicketMensajes on a.MensajeId equals m.Id
                          where a.Id == fileId && m.TicketId == ticketId && (admin || !m.EsNotaInterna)
                          select new { a.NombreArchivo, a.TipoMime, a.Contenido, a.StorageKey }).SingleOrDefaultAsync(ct);
        if (file is null || await store.LoadAsync(file.Contenido, file.StorageKey, ct) is not { } content) return Missing;
        return new ArchivoTicket(file.NombreArchivo, file.TipoMime, content);
    }

    public async Task<Result<DestinoTicket>> Create(NuevoTicket input, CancellationToken ct)
    {
        if (!CanUse(false)) return Forbidden;
        if (!Enum.IsDefined(input.Tipo) || !Enum.IsDefined(input.Prioridad) || input.Asunto.Trim().Length is < 4 or > 180 ||
            input.Modulo.Trim().Length is < 1 or > 80 || input.Contenido.Trim().Length is < 15 or > 8000 ||
            !ValidTechnicalData(input.DatosTecnicos))
            return Error.Validation("ticket.invalid", "Revisa el módulo, asunto y descripción del reporte.");
        var now = clock.GetUtcNow();
        var ticket = Ticket.Crear(tenant.CompanyId!.Value, user.UserId!.Value, input.Tipo, input.Modulo.Trim(),
            input.Prioridad, input.Asunto.Trim(), input.DatosTecnicos, now);
        tenantDb.Tickets.Add(ticket);
        AddMessage(tenantDb, ticket, user.UserId, false, false, input.Contenido.Trim(), input.Adjuntos, now);
        AddMessage(tenantDb, ticket, null, true, false,
            "Recibimos tu reporte. El equipo de desarrollo lo revisará y te responderá aquí.", [], now.AddMilliseconds(1));
        await tenantDb.SaveChangesAsync(ct);
        return Destination(ticket);
    }

    public async Task<Result<DestinoTicket>> Send(Guid id, bool admin, bool note, string content,
        IReadOnlyList<ArchivoTicket> attachments, CancellationToken ct)
    {
        if (!CanUse(admin) || note && !admin) return Forbidden;
        var ticket = await Visible(admin, false).SingleOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null) return Missing;
        var body = content.Trim();
        if (body.Length > 8000 || body.Length == 0 && attachments.Count == 0)
            return Error.Validation("ticket.message", "Escribe un mensaje o adjunta un archivo.");
        if (ticket.Estado == EstadoTicket.Cerrado && !note) return StateConflict;
        var db = Context(admin);
        var now = clock.GetUtcNow();
        if (!admin && ticket.Estado == EstadoTicket.Resuelto)
        {
            if (!ticket.PuedeReabrir(now)) return StateConflict;
            ChangeState(db, ticket, EstadoTicket.EnRevision, false, user.UserId, now);
        }
        AddMessage(db, ticket, user.UserId, admin, note, body, attachments, now);
        if (!admin && ticket.Estado == EstadoTicket.EsperandoRespuesta)
            ChangeState(db, ticket, EstadoTicket.EnRevision, false, user.UserId, now);
        ticket.Mensaje(admin, note, now);
        await db.SaveChangesAsync(ct);
        return Destination(ticket);
    }

    public async Task<Result<DestinoTicket>> Patch(Guid id, CambiosTicket change, CancellationToken ct)
    {
        if (!CanUse(true)) return Forbidden;
        var ticket = await systemDb.Tickets.SingleOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null) return Missing;
        if (change.Estado is { } state && !ticket.PuedeCambiarA(state)) return StateConflict;
        if (change.Prioridad is { } invalid && !Enum.IsDefined(invalid))
            return Error.Validation("ticket.priority", "La prioridad seleccionada no es válida.");
        if (change.CambiarAsignacion && change.AsignadoAId is { } assignee &&
            !(await agents.ListarAsync(ct)).Any(a => a.Id == assignee))
            return Error.Validation("ticket.assignment", "Selecciona un superadministrador activo.");
        var now = clock.GetUtcNow();
        if (change.Estado is { } next && next != ticket.Estado)
            ChangeState(systemDb, ticket, next, true, user.UserId, now);
        if (change.Prioridad is { } priority && priority != ticket.Prioridad)
        {
            systemDb.TicketEventos.Add(TicketEvento.Crear(ticket, TipoEventoTicket.PrioridadCambiada,
                ticket.Prioridad.ToString(), priority.ToString(), user.UserId, now));
            ticket.CambiarPrioridad(priority, now);
        }
        if (change.CambiarAsignacion && change.AsignadoAId != ticket.AsignadoAId)
        {
            var ids = new[] { ticket.AsignadoAId, change.AsignadoAId }.OfType<Guid>();
            var names = await users.GetAsync(ids, ct);
            string? Name(Guid? id) => id is { } who ? names.GetValueOrDefault(who)?.FullName : null;
            systemDb.TicketEventos.Add(TicketEvento.Crear(ticket, TipoEventoTicket.Asignado,
                Name(ticket.AsignadoAId), Name(change.AsignadoAId), user.UserId, now));
            ticket.Asignar(change.AsignadoAId, now);
        }
        await systemDb.SaveChangesAsync(ct);
        return Destination(ticket);
    }

    public async Task<Result<DestinoTicket>> UserState(Guid id, string action, string? message,
        CalificarTicket? rating, CancellationToken ct)
    {
        if (!CanUse(false)) return Forbidden;
        var ticket = await Visible(false, false).SingleOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null) return Missing;
        var now = clock.GetUtcNow();
        if (action == "confirmar" && ticket.Estado == EstadoTicket.Resuelto)
            ChangeState(tenantDb, ticket, EstadoTicket.Cerrado, false, user.UserId, now);
        else if (action == "reabrir" && ticket.PuedeReabrir(now))
        {
            if (message?.Trim() is not { Length: > 0 and <= 8000 } body)
                return Error.Validation("ticket.reopen", "Describe por qué reabres el ticket.");
            ChangeState(tenantDb, ticket, EstadoTicket.EnRevision, false, user.UserId, now);
            AddMessage(tenantDb, ticket, user.UserId, false, false, body, [], now.AddMilliseconds(1));
            ticket.Mensaje(false, false, now);
        }
        else if (action == "calificar" && ticket.Estado == EstadoTicket.Cerrado)
        {
            if (rating is not { Calificacion: >= 1 and <= 5 } || rating.Comentario?.Length > 1000)
                return Error.Validation("ticket.rating", "La calificación debe estar entre 1 y 5.");
            ticket.Calificar(rating.Calificacion, rating.Comentario?.Trim());
        }
        else return StateConflict;
        await tenantDb.SaveChangesAsync(ct);
        return Destination(ticket);
    }

    public async Task<Result<DestinoTicket>> Read(Guid id, bool admin, CancellationToken ct)
    {
        if (!CanUse(admin)) return Forbidden;
        var ticket = await Visible(admin).SingleOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null) return Missing;
        var lastRead = admin ? ticket.SoporteLeidoEn : ticket.UsuarioLeidoEn;
        var lastMessage = admin ? ticket.UltimoUsuarioEn : ticket.UltimoSoporteEn;
        if ((admin || ticket.UsuarioId == user.UserId) && lastMessage is { } through &&
            (lastRead is null || through > lastRead))
        {
            var db = Context(admin);
            var now = clock.GetUtcNow();
            ticket.Leer(admin, now);
            await db.SaveChangesAsync(ct);
            await db.TicketMensajes.Where(m => m.TicketId == id && m.EsSoporte != admin &&
                !m.EsNotaInterna && m.LeidoEn == null && m.CreadoEn <= through)
                .ExecuteUpdateAsync(b => b.SetProperty(m => m.LeidoEn, now), ct);
        }
        return Destination(ticket);
    }

    public async Task<Result<DestinoTicket>> GetDestination(Guid id, bool admin, CancellationToken ct)
    {
        if (!CanUse(admin)) return Forbidden;
        var ticket = await Visible(admin).AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null) return Missing;
        return Destination(ticket);
    }

    public Task<IReadOnlyList<OpcionSoporte>> Agents(CancellationToken ct) => agents.ListarAsync(ct);

    public async Task<IReadOnlyList<OpcionSoporte>> Companies(CancellationToken ct) =>
        await systemDb.Companies.OrderBy(c => c.Name).Select(c => new OpcionSoporte(c.Id, c.Name)).ToListAsync(ct);

    private static bool ValidTechnicalData(string? json)
    {
        if (json is null) return true;
        if (json.Length > 4096) return false;
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 3 });
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException) { return false; }
    }

    private static DestinoTicket Destination(Ticket t) => new(t.Id, t.CompanyId, t.UsuarioId);

    private static void AddMessage(IAppDbContext db, Ticket ticket, Guid? author, bool support, bool note,
        string content, IReadOnlyList<ArchivoTicket> files, DateTimeOffset now)
    {
        var message = TicketMensaje.Crear(ticket, author, support, note, content, now);
        db.TicketMensajes.Add(message);
        foreach (var file in files)
            db.TicketAdjuntos.Add(TicketAdjunto.Crear(message, file.Nombre, file.Mime, file.Bytes));
    }

    public static void ChangeState(IAppDbContext db, Ticket ticket, EstadoTicket status, bool support, Guid? actor,
        DateTimeOffset now)
    {
        db.TicketEventos.Add(TicketEvento.Crear(ticket, TipoEventoTicket.EstadoCambiado,
            ticket.Estado.ToString(), status.ToString(), actor, now));
        ticket.CambiarEstado(status, support, now);
    }
}

public sealed class CloseResolvedTicketsJob(ISystemDbContext db, TimeProvider clock)
{
    public const string Id = "close-resolved-tickets";

    public async Task RunAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var deadline = now.AddDays(-7);
        var tickets = await db.Tickets.Where(t => t.Estado == EstadoTicket.Resuelto && t.ResueltoEn < deadline).ToListAsync(ct);
        foreach (var ticket in tickets)
            TicketService.ChangeState(db, ticket, EstadoTicket.Cerrado, true, null, now);
        await db.SaveChangesAsync(ct);
    }
}

