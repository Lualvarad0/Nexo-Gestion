using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;

namespace Nexo.Application.Service;

public sealed record BoardSettings(int UmbralAmbarDias = 3, int UmbralRojoDias = 7,
    int GarantiaDiasDefault = 30, bool PermiteRepararSinAprobacion = false, bool NotificarPorCorreo = false);
public sealed record BoardTechnician(Guid Id, string Name, string Iniciales);
public sealed record BoardItem(Guid Id, string Codigo, string TipoEquipo, string Marca, string Modelo, string Serie,
    string Cliente, string Identificacion, string Falla, BoardTechnician Tecnico, bool Urgente, ServiceOrderStatus Estado,
    DateTimeOffset EstadoDesde, int DiasEnEstado, DateTimeOffset CreadoEn, DateOnly? GarantiaHasta,
    string Trabajo, decimal Monto, decimal Saldo, uint RowVersion, string? EstadoPresupuesto, bool GarantiaAplicable)
{
    /// <summary>Indicador «Esperando repuesto» (Inventario). No cambia el estado de la orden.</summary>
    public bool EsperandoRepuesto { get; init; }
    public string? NotaRepuesto { get; init; }
}
public sealed record BoardColumn(ServiceOrderStatus Estado, int Total, int Atrasadas, int Criticas, IReadOnlyList<BoardItem> Items);
public sealed record BoardView(IReadOnlyList<BoardColumn> Columnas, IReadOnlyList<PersonRef> Tecnicos, BoardSettings Configuracion);
public sealed record BoardPage(IReadOnlyList<BoardItem> Items, int Total, int Pagina, int Tamano);
public sealed record BoardHistory(IReadOnlyList<BoardItem> Items, DateOnly? GarantiaVigenteHasta);
public sealed record BoardTransition(ServiceOrderStatus Hacia, string? Requiere);
public sealed record BoardQuote(decimal Monto, string Detalle);
public sealed record BoardReport(string TrabajoRealizado, int GarantiaDias);
public sealed record BoardDelivery(string RecibeNombre, string RecibeCedula, string? FormaPago);
public sealed record BoardMove(ServiceOrderStatus Hacia, uint RowVersion, BoardQuote? Presupuesto, BoardReport? Informe, BoardDelivery? Entrega);
public sealed record BoardUndo(Guid EventoId);
public sealed record BoardQuoteDecision(bool Aprobado, uint RowVersion);
public sealed record BoardMoved(Guid EventoId, BoardItem Orden);

public sealed class ServiceBoard(IAppDbContext db, ITenantContext tenant, ICurrentUser user, IUserDirectory directory, TimeProvider clock,
    IHandler<SendServicePickupReminderCommand, Done> pickups,
    Inventory.MaterialsService materials)
{
    private static readonly TimeZoneInfo Ecuador = TimeZoneInfo.FindSystemTimeZoneById("America/Guayaquil");
    private static readonly ServiceOrderStatus[] States = Enum.GetValues<ServiceOrderStatus>();
    private static readonly Error Missing = Error.NotFound("service.order_missing", "No encontramos esa orden.");
    private static readonly Error Changed = Error.Conflict("service.changed", "Otra persona cambió esta orden; recarga el tablero.");
    private DateOnly Today => LocalDay(clock.GetUtcNow());
    private static DateOnly LocalDay(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Ecuador).DateTime);
    private static DateTimeOffset StartDay(DateOnly day) => new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-5)).ToUniversalTime();

    public static IReadOnlyDictionary<ServiceOrderStatus, BoardTransition[]> Transitions { get; } =
        new Dictionary<ServiceOrderStatus, BoardTransition[]>
        {
            [ServiceOrderStatus.Received] = [new(ServiceOrderStatus.Diagnosing, null)],
            [ServiceOrderStatus.Diagnosing] = [new(ServiceOrderStatus.PendingApproval, "presupuesto"), new(ServiceOrderStatus.Repairing, null), new(ServiceOrderStatus.ReadyForDelivery, "informe")],
            [ServiceOrderStatus.PendingApproval] = [new(ServiceOrderStatus.Repairing, null), new(ServiceOrderStatus.ReadyForDelivery, "informe")],
            [ServiceOrderStatus.Repairing] = [new(ServiceOrderStatus.ReadyForDelivery, "informe"), new(ServiceOrderStatus.PendingApproval, "presupuesto")],
            [ServiceOrderStatus.ReadyForDelivery] = [new(ServiceOrderStatus.Delivered, "entrega")],
            [ServiceOrderStatus.Delivered] = [],
        };

    private async Task<Company> Company(Guid id, CancellationToken ct) => await db.Companies.SingleAsync(c => c.Id == id, ct);

    private DateOnly PromisedToday(Company company) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(clock.GetUtcNow(), company.TimeZone).DateTime);

    private static BoardSettings Settings(Company company)
    {
        var prefs = company.ReadTechnicalPreferences();
        return new(prefs.BoardAmberDays, prefs.BoardRedDays, prefs.WarrantyDays, prefs.RepairWithoutApproval, prefs.BoardNotifyByEmail);
    }

    public async Task<Result<BoardSettings>> GetSettings(CancellationToken ct) =>
        tenant.CompanyId is { } id ? Settings(await Company(id, ct)) : Guard.NoCompany;

    public async Task<Result<BoardSettings>> SaveSettings(BoardSettings settings, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } id) return Guard.NoCompany;
        if (settings.UmbralAmbarDias < 1 || settings.UmbralRojoDias <= settings.UmbralAmbarDias ||
            settings.UmbralRojoDias > 365 || settings.GarantiaDiasDefault is < 0 or > 3650)
            return Error.Validation("service.thresholds", "Revisa los umbrales y días de garantía.");
        var company = await Company(id, ct);
        company.SetTechnicalPreferences(company.ReadTechnicalPreferences() with
        {
            BoardAmberDays = settings.UmbralAmbarDias, BoardRedDays = settings.UmbralRojoDias,
            WarrantyDays = settings.GarantiaDiasDefault, RepairWithoutApproval = settings.PermiteRepararSinAprobacion, BoardNotifyByEmail = settings.NotificarPorCorreo,
        });
        await db.SaveChangesAsync(ct);
        return settings;
    }

    private sealed class Row
    {
        public required ServiceOrder Order { get; init; }
        public required string Customer { get; init; }
        public required string Identification { get; init; }
        public bool Urgent { get; init; }
        public bool UnderWarranty { get; init; }
    }
    private IQueryable<Row> Query()
    {
        var today = Today;
        return
        from o in db.ServiceOrders.AsNoTracking().Where(x => x.CancellationReason == null)
        join c in db.Customers.IgnoreQueryFilters(["SoftDelete"]).AsNoTracking() on o.CustomerId equals c.Id
        join i in db.ServiceIntakes.AsNoTracking() on o.Id equals i.OrderId into intake
        from i in intake.DefaultIfEmpty()
                select new Row
        {
            Order = o, Customer = c.Name, Identification = c.IdNumber,
            Urgent = (i != null ? i.Priority : o.LegacyPriority) == IntakePriority.Urgente,
            UnderWarranty = o.SerialNumber != "" && db.ServiceOrders.Any(p => p.Id != o.Id &&
                p.SerialNumber.ToUpper() == o.SerialNumber.ToUpper() && p.WarrantyUntil >= today),
        };
    }

    private IQueryable<Row> Filter(string? q, Guid? technician, string? priority, BoardSettings settings, Guid? branch, DateOnly promisedToday)
    {
        var query = Query();
        if (branch is { } branchId) query = query.Where(x => x.Order.BranchId == branchId);
        if (priority == "repuesto") query = query.Where(x => x.Order.WaitingForParts && x.Order.Status != ServiceOrderStatus.Delivered);
        if (priority == "sin-espera") query = query.Where(x => !x.Order.WaitingForParts);
        if (priority == "fecha-prometida")
            query = query.Where(x => x.Order.Status != ServiceOrderStatus.Delivered &&
                (x.Order.LegacyPromise < promisedToday || db.ServiceIntakes.Any(i => i.OrderId == x.Order.Id && i.EstimatedDelivery < promisedToday)));
        if (technician is { } id) query = query.Where(x => x.Order.TechnicianUserId == id);
        if (priority == "urgente") query = query.Where(x => x.Urgent);
        if (priority == "atrasada")
        {
            var limit = StartDay(Today.AddDays(1 - settings.UmbralAmbarDias));
            query = query.Where(x => x.Order.Status != ServiceOrderStatus.Delivered && x.Order.StateSince < limit);
        }
        if (q?.Trim() is not { Length: > 0 } term) return query;
        term = term.ToLowerInvariant().Replace('á','a').Replace('é','e').Replace('í','i').Replace('ó','o').Replace('ú','u').Replace('ü','u');
        var order = term.StartsWith("st-", StringComparison.Ordinal) ? term[3..].TrimStart('0') : term;
        return query.Where(x => (x.Order.SerialNumber + " " + x.Order.Brand + " " + x.Order.Model + " " + x.Customer + " " +
            x.Order.ReportedIssue).ToLower().Replace("á","a").Replace("é","e").Replace("í","i")
            .Replace("ó","o").Replace("ú","u").Replace("ü","u").Contains(term) ||
            (order != "" && x.Order.Number.ToString().Contains(order)));
    }

    private async Task<IReadOnlyList<BoardItem>> Items(IReadOnlyList<Row> rows, CancellationToken ct)
    {
        var people = await directory.GetAsync(rows.Select(x => x.Order.TechnicianUserId).Distinct().ToArray(), ct);
        var today = Today;
        return rows.Select(x =>
        {
            var o = x.Order;
            var name = people.GetValueOrDefault(o.TechnicianUserId)?.FullName ?? "Técnico";
            var initials = string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(part => char.ToUpperInvariant(part[0])));
            return new BoardItem(o.Id, o.Code, o.DeviceType, o.Brand, o.Model, o.SerialNumber, x.Customer, x.Identification,
                o.ReportedIssue, new(o.TechnicianUserId, name, initials),
                x.Urgent, o.Status, o.StateSince, Math.Max(0, today.DayNumber - LocalDay(o.StateSince).DayNumber),
                o.ReceivedAt, o.WarrantyUntil, o.WorkPerformed, o.ServiceValue, o.Balance, o.RowVersion, o.QuoteState, x.UnderWarranty)
            { EsperandoRepuesto = o.WaitingForParts, NotaRepuesto = o.WaitingForPartsNote };
        }).ToArray();
    }

    public async Task<Result<BoardView>> Board(string? q, Guid? technician, string? priority, CancellationToken ct, Guid? branch = null)
    {
        if (tenant.CompanyId is not { } id) return Guard.NoCompany;
        var company = await Company(id, ct);
        var settings = Settings(company);
        var cutoff = StartDay(Today.AddDays(-6));
        var rows = await Filter(q, technician, priority, settings, branch, PromisedToday(company)).Where(x => x.Order.Status != ServiceOrderStatus.Delivered ||
            x.Order.StateSince >= cutoff).OrderByDescending(x => x.Urgent).ThenBy(x => x.Order.StateSince).ToListAsync(ct);
        var items = await Items(rows, ct);
        var techIds = await db.Memberships.Where(x => x.Status == MembershipStatus.Active &&
            (x.Role == CompanyRole.Technician || x.Role == CompanyRole.Supervisor)).Select(x => x.UserId).ToListAsync(ct);
        var names = await directory.GetAsync(techIds, ct);
        var cols = States.Select(state =>
        {
            var selected = items.Where(x => x.Estado == state);
            var list = (state == ServiceOrderStatus.Delivered ? selected.OrderByDescending(x => x.EstadoDesde) : selected).ToArray();
            return new BoardColumn(state, list.Length,
                state == ServiceOrderStatus.Delivered ? 0 : list.Count(x => x.DiasEnEstado >= settings.UmbralAmbarDias),
                state == ServiceOrderStatus.Delivered ? 0 : list.Count(x => x.DiasEnEstado >= settings.UmbralRojoDias), list);
        }).ToArray();
        return new BoardView(cols, names.Values.OrderBy(x => x.FullName).Select(x => new PersonRef(x.Id, x.FullName)).ToArray(), settings);
    }

    public async Task<Result<BoardPage>> List(ServiceOrderStatus? status, string? q, Guid? technician, string? priority,
        string? sort, int page, int size, CancellationToken ct, Guid? branch = null)
    {
        if (tenant.CompanyId is not { } id) return Guard.NoCompany;
        var company = await Company(id, ct);
        var settings = Settings(company);
        var query = Filter(q, technician, priority, settings, branch, PromisedToday(company));
        query = status is { } value ? query.Where(x => x.Order.Status == value) : query.Where(x => x.Order.Status != ServiceOrderStatus.Delivered);
        var total = await query.CountAsync(ct);
        size = Math.Clamp(size, 1, 100);
        page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling((double)total / size)));
        var ordered = sort switch
        {
            "codigo" => query.OrderBy(x => x.Order.Number), "-codigo" => query.OrderByDescending(x => x.Order.Number),
            "equipo" => query.OrderBy(x => x.Order.Model), "-equipo" => query.OrderByDescending(x => x.Order.Model),
            "cliente" => query.OrderBy(x => x.Customer), "-cliente" => query.OrderByDescending(x => x.Customer),
            "falla" => query.OrderBy(x => x.Order.ReportedIssue), "-falla" => query.OrderByDescending(x => x.Order.ReportedIssue),
            "estado" => query.OrderBy(x => x.Order.Status), "-estado" => query.OrderByDescending(x => x.Order.Status),
            "tecnico" => query.OrderBy(x => x.Order.TechnicianUserId), "-tecnico" => query.OrderByDescending(x => x.Order.TechnicianUserId),
            "-edad" => query.OrderByDescending(x => x.Order.StateSince), _ => query.OrderBy(x => x.Order.StateSince),
        };
        var rows = await ordered.ThenBy(x => x.Order.Id).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new BoardPage(await Items(rows, ct), total, page, size);
    }

    public async Task<Result<BoardHistory>> History(string? serial, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        if (serial?.Trim() is not { Length: > 0 and <= 60 } value) return new BoardHistory([], null);
        var upper = value.ToUpperInvariant();
        var rows = await Query().Where(x => x.Order.SerialNumber.ToUpper() == upper)
            .OrderBy(x => x.Order.Status == ServiceOrderStatus.Delivered).ThenByDescending(x => x.Order.ReceivedAt).ToListAsync(ct);
        var today = Today;
        return new BoardHistory(await Items(rows, ct), rows.Where(x => x.Order.WarrantyUntil >= today).Max(x => x.Order.WarrantyUntil));
    }

    public async Task<Result<BoardMoved>> Move(Guid id, BoardMove request, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } company || user.UserId is not { } actor) return Guard.NoCompany;
        var order = await ServiceShared.LoadAsync(db, id, ct);
        if (order.IsFailure) return order.Error!;
        var o = order.Value;
        if (o.RowVersion != request.RowVersion) return Changed;
        if (o.IsClosed) return Changed;
        var transition = Transitions[o.Status].FirstOrDefault(t => t.Hacia == request.Hacia);
        if (transition is null) return Error.Conflict("service.transition", "La orden no puede pasar a ese estado desde su estado actual.");
        var configuration = await Company(company, ct);
        var settings = Settings(configuration);
        var preferences = configuration.ReadTechnicalPreferences();
        var exceedsLimit = preferences.Workshop?.RepairLimit is decimal limit &&
            Math.Max(o.CalculateQuote(preferences.ServiceVat ?? 15).Total, o.EstimatedCost ?? 0) > limit;
        if (request.Hacia == ServiceOrderStatus.Repairing &&
            (o.Status == ServiceOrderStatus.PendingApproval ? o.QuoteState != "Aprobado" :
                (!settings.PermiteRepararSinAprobacion || exceedsLimit) && !(o.ServiceValue == 0 && await HasWarranty(o, ct))))
            return Error.Conflict("service.approval_required", "Registra la aprobación del presupuesto antes de reparar.");
        if (o.Status == ServiceOrderStatus.PendingApproval && request.Hacia == ServiceOrderStatus.ReadyForDelivery && o.QuoteState != "Rechazado")
            return Error.Conflict("service.rejection_required", "Registra el rechazo del presupuesto antes de devolver el equipo sin reparar.");
        var now = clock.GetUtcNow();
        var before = o.CaptureBoardState();
        if (transition.Requiere == "presupuesto")
        {
            if (request.Presupuesto is not { Monto: >= 0 and <= 100000000 } quote || quote.Detalle?.Trim().Length is not (>= 4 and <= 2000))
                return Error.Validation("service.quote", "Ingresa el monto y el detalle del presupuesto.");
            var sent = o.SendQuote(await ServiceShared.Rate(db, o, ct), quote.Detalle.Trim(), now);
            if (sent.IsFailure) return sent.Error!;
            await materials.ReleaseReservationsAsync(o, ct);
        }
        if (o.Status == ServiceOrderStatus.Repairing && request.Hacia == ServiceOrderStatus.ReadyForDelivery &&
            (o.WaitingForParts || o.Checks.All(x => x.Key != "final-test") || o.Parts.Any(p => p.ProductId != null && !p.Confirmed && p.VisitId == null)))
            return Error.Conflict("service.test", "Completa los repuestos y la prueba final en la ficha.");
        if (transition.Requiere == "informe")
        {
            if (request.Informe is not { GarantiaDias: >= 0 and <= 3650 } report || report.TrabajoRealizado?.Trim().Length is not (>= 4 and <= 2000))
                return Error.Validation("service.report", "Ingresa el informe técnico y los días de garantía.");
            o.SetBoardReport(report.TrabajoRealizado.Trim(), report.GarantiaDias,
                report.GarantiaDias == 0 ? null : Today.AddDays(report.GarantiaDias));
        }
        if (transition.Requiere == "entrega")
        {
            if (!user.HasPermission(Module.Service, PermissionAction.Deliver))
                return Error.Forbidden("order.delivery", "Solo caja o administración puede entregar.");
            if (request.Entrega is not { } delivery || delivery.RecibeNombre?.Trim().Length is not (>= 2 and <= 120) ||
                delivery.RecibeCedula is not { Length: >= 10 and <= 13 } || !delivery.RecibeCedula.All(char.IsAsciiDigit) ||
                o.Balance > 0 && !TechnicalPreferences.SupportedPaymentMethods.Contains(delivery.FormaPago ?? ""))
                return Error.Validation("service.delivery", "Completa los datos de la persona que retira y la forma de pago si hay saldo.");
            if (o.QuoteState != "Rechazado")
            {
                var stock = await materials.ConsumeParts(o, null, ct);
                if (stock.IsFailure) return stock.Error!;
            }
            o.SetBoardDelivery(delivery.RecibeNombre.Trim(), delivery.RecibeCedula, delivery.FormaPago, now, actor);
            var secrets = await db.ServiceEquipmentSecrets.Where(s => s.OrderId == id && s.ErasedAt == null).ToListAsync(ct);
            foreach (var secret in secrets) secret.Erase(now);
        }
        if (request.Hacia == ServiceOrderStatus.Repairing && o.QuoteState == "Aprobado")
            await materials.ReserveForApprovedQuoteAsync(o, ct);
        var ev = o.MoveOnBoard(request.Hacia, before, actor, now);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Changed; }
        if (!o.QuoteToken.HasValue && settings.NotificarPorCorreo && request.Hacia == ServiceOrderStatus.ReadyForDelivery)
            await pickups.Handle(new SendServicePickupReminderCommand(id), ct);
        return new BoardMoved(ev.Id, (await Items(await Query().Where(x => x.Order.Id == id).ToListAsync(ct), ct)).Single());
    }

    private async Task<bool> HasWarranty(ServiceOrder order, CancellationToken ct)
    {
        if (order.SerialNumber.Length == 0) return false;
        var today = Today;
        return await db.ServiceOrders.AnyAsync(o => o.Id != order.Id && o.SerialNumber.ToUpper() == order.SerialNumber.ToUpper() &&
            o.WarrantyUntil >= today, ct);
    }

    public async Task<Result<BoardItem>> Undo(Guid id, BoardUndo request, CancellationToken ct, bool supervisorOverride = false)
    {
        if (tenant.CompanyId is null || user.UserId is not { } actor) return Guard.NoCompany;
        var result = await ServiceShared.LoadAsync(db, id, ct);
        if (result.IsFailure) return result.Error!;
        var order = result.Value;
        if (order.CancellationReason != null) return Changed;
        var last = order.StatusChanges.OrderByDescending(x => x.At).ThenByDescending(x => x.Id).FirstOrDefault();
        var supervisor = user.Role is CompanyRole.Supervisor or CompanyRole.CompanyAdmin or CompanyRole.CompanyOwner;
        if (last is null || (request.EventoId != Guid.Empty || !supervisorOverride) && last.Id != request.EventoId || last.BoardBefore is null || last.Status != order.Status ||
            !(supervisorOverride && supervisor) && (last.ByUserId != actor || clock.GetUtcNow() - last.At > TimeSpan.FromMinutes(5)))
            return Error.Conflict("service.undo", "Solo puedes deshacer el último movimiento propio durante cinco minutos.");
        if (last.Status == ServiceOrderStatus.PendingApproval && order.QuoteToken.HasValue)
            return Error.Conflict("service.sent", "El presupuesto ya tiene un enlace emitido. Crea una nueva versión.");
        order.UndoBoardMove(last, actor, clock.GetUtcNow());
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Changed; }
        return (await Items(await Query().Where(x => x.Order.Id == id).ToListAsync(ct), ct)).Single();
    }

    public async Task<Result<BoardItem>> DecideQuote(Guid id, BoardQuoteDecision request, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var o = await db.ServiceOrders.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (o is null) return Missing;
        if (o.RowVersion != request.RowVersion) return Changed;
        if (o.IsClosed || o.Status != ServiceOrderStatus.PendingApproval || o.QuoteState != "Enviado")
            return Error.Conflict("service.quote_decision", "Esta orden no tiene un presupuesto pendiente de respuesta.");
        o.DecideBoardQuote(request.Aprobado, clock.GetUtcNow());
        // Inventario: al aprobar se reservan los repuestos del presupuesto; al rechazar se liberan.
        if (request.Aprobado) await materials.ReserveForApprovedQuoteAsync(o, ct);
        else await materials.ReleaseReservationsAsync(o, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Changed; }
        return (await Items(await Query().Where(x => x.Order.Id == id).ToListAsync(ct), ct)).Single();
    }
}
