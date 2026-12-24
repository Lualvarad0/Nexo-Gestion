using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Application.Service;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;
using Nexo.Domain.Visits;

namespace Nexo.Application.Visits;

public sealed record FieldVisitDto(Guid Id, string Codigo, Guid ClienteId, string Cliente, string? Contacto, string? Telefono,
    Guid TecnicoId, string Tecnico, string Tipo, DateOnly Fecha, TimeOnly Hora, int DuracionMinutos, string Direccion,
    string? Referencia, double? Latitud, double? Longitud, string Descripcion, decimal Saldo, VisitStatus Estado,
    DateTimeOffset? SalioEn, DateTimeOffset? LlegoEn, DateTimeOffset? FinalizoEn, uint RowVersion, string? Orden,
    bool Firmada, decimal Cobrado, bool TieneInforme, Guid? OrdenId, bool PrefersCall, bool AcceptsWhatsApp, bool ConsentAnswered);
public sealed record FieldVisitDay(DateOnly Fecha, int Total);
public sealed record FieldVisitVersion(uint RowVersion, double? Latitud = null, double? Longitud = null);
public sealed record FieldVisitChange(uint RowVersion, string? Motivo, DateOnly? Fecha, TimeOnly? Hora, bool AvisarCliente = false);
public sealed record FieldVisitFinish(uint RowVersion, string Trabajo, VisitVerification[]? Verificaciones, string? Velocidad,
    decimal Cobrado, string? FormaPago, string? FirmadoPor, string? MotivoAusencia, bool Entregar = false, string? Cedula = null, string[]? Requisitos = null);
public sealed record FieldVisitSchedule(Guid ClienteId, string? Direccion, string Tipo, DateOnly Fecha, TimeOnly Hora,
    int DuracionMinutos, Guid TecnicoId, string? Contacto, string? Telefono, string Descripcion, decimal Saldo,
    string? Referencia = null, uint RowVersion = 0, string? Ciudad = null, string? Provincia = null, double? Latitud = null, double? Longitud = null);
public sealed record OnSiteRequest(Guid ClienteId, string? Direccion, string TipoTrabajo, DateOnly Fecha, TimeOnly Hora,
    int DuracionMinutos, Guid TecnicoId, string Descripcion, decimal? ValorEstimado, string? Contacto, string? Telefono, string? Referencia = null, decimal Abono = 0, bool ConfirmarWhatsapp = false,
    Dictionary<string, string>? DatosTrabajo = null, OnSiteMaterial[]? Materiales = null, string? GuardarDireccion = null, double? Latitud = null, double? Longitud = null, bool Recordatorio = false);
public sealed record OnSiteReserved(string Nombre, decimal Cantidad, string Ubicacion);
public sealed record OnSiteCreated(Guid OrdenId, Guid VisitaId, string? Codigo = null, string? Whatsapp = null, IReadOnlyList<OnSiteReserved>? Reservas = null);
public sealed record FieldVisitResponse(FieldVisitDto Visita, string? Whatsapp, string? Aviso = null);
public sealed record VisitNotifications(bool Reprogramar, bool Finalizar, bool Recordar);
public sealed record FieldVisitSettings(VisitNotifications Avisos, Dictionary<string, VisitChecklist> Tipos, IReadOnlyList<string> FormasPago, DateOnly Hoy, IReadOnlyList<RequirementDto> Entrega);
public sealed record ReportMaterial(decimal Quantity, string Description, decimal? Price);
public sealed record VisitFile(byte[] Content, string? Mime, bool IsSignature);
public sealed record FieldVisitDocument(string Company, string Label, FieldVisitDto Visit, VisitFieldReport Report, IReadOnlyList<VisitFile> Files, IReadOnlyList<ReportMaterial> Materials,
    string? TaxId, string? Address, string? Phone, byte[]? Logo, string Initials, DateOnly? Warranty);
public sealed record FieldVisitImage(IntakeImagePayload Payload, bool Signature);

public sealed partial class FieldVisits(IAppDbContext db, ITenantContext tenant, ICurrentUser user, IUserDirectory directory,
    TimeProvider clock, IIntakeTransaction transactions, Nexo.Application.Inventory.StockLedger ledger,
    IHandler<DeliverServiceOrderCommand, Done> delivery, IFileStore store)
{
    private static readonly Error Changed = Error.Conflict("visit.changed", "Esta visita cambió; recarga para ver su estado.");
    private static readonly Error Forbidden = Error.Forbidden("visit.not_assigned", "Solo puedes consultar y actualizar tus visitas.");
    private static readonly Dictionary<string, VisitChecklist> Defaults = new(StringComparer.Ordinal)
    {
        ["Instalacion"] = new(["Internet funcionando en todos los puntos", "Se entregaron las claves WiFi al cliente",
            "Se cambió la clave de administración por defecto"], true),
        ["Mantenimiento"] = new(["Equipos encienden correctamente", "Se limpiaron y revisaron todos los equipos"], false),
        ["RetiroEntrega"] = new([], false),
        ["RevisionCotizacion"] = new([], false),
    };

    private DateOnly Today => VisitShared.Today(clock);
    private bool Admin => user.Role is CompanyRole.CompanyOwner or CompanyRole.CompanyAdmin or CompanyRole.GeneralManager;
    private bool MaySchedule => user.HasPermission(Module.Visits, PermissionAction.Create);
    private bool Active => tenant.CompanyId.HasValue && user.UserId.HasValue && !user.IsSupportSession;

    private Task<Company> Company(CancellationToken ct) => db.Companies.SingleAsync(c => c.Id == tenant.CompanyId, ct);
    public static Dictionary<string, VisitChecklist> InitialChecks() =>
        Defaults.ToDictionary(x => x.Key, x => new VisitChecklist([.. x.Value.Checks], x.Value.Speed));

    private static Dictionary<string, VisitChecklist> Checks(TechnicalPreferences prefs) =>
        Defaults.ToDictionary(x => x.Key, x => prefs.FieldVisitChecklists?.GetValueOrDefault(x.Key) ?? x.Value);

    public async Task<Result<FieldVisitSettings>> Configure(Dictionary<string, VisitChecklist> types, CancellationToken ct, VisitNotifications? alerts = null)
    {
        if (!Active || !Admin) return Forbidden;
        if (types.Count != Defaults.Count || types.Any(pair => !Defaults.ContainsKey(pair.Key) ||
            pair.Value?.Checks is not { Length: <= 20 } items ||
            items.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 150) ||
            items.Select(s => s.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Length))
            return Error.Validation("visit.checks", "Usa hasta 20 verificaciones distintas por tipo de hasta 150 caracteres.");
        var company = await Company(ct);
        var prefs = company.ReadTechnicalPreferences();
        company.SetTechnicalPreferences(prefs with
        {
            NotifyVisitReschedule = alerts?.Reprogramar ?? prefs.NotifyVisitReschedule,
            NotifyVisitReport = alerts?.Finalizar ?? prefs.NotifyVisitReport,
            NotifyVisitReminder = alerts?.Recordar ?? prefs.NotifyVisitReminder,
            FieldVisitChecklists = types.ToDictionary(x => x.Key, x => new VisitChecklist(
                x.Value.Checks.Select(text => text.Trim()).ToArray(), x.Value.Speed))
        });
        await db.SaveChangesAsync(ct);
        return await Options(ct);
    }

    private Result<IQueryable<Visit>> Scope(Guid? tech)
    {
        if (!Active) return Forbidden;
        var query = db.Visits.AsNoTracking();
        if (!Admin && tech.HasValue && tech != user.UserId) return Forbidden;
        var filter = Admin ? tech : user.UserId;
        return Result.Success(filter.HasValue ? query.Where(v => v.AssignedUserId == filter) : query);
    }

    private async Task<Result<Visit>> Find(Guid id, CancellationToken ct)
    {
        if (!Active) return Forbidden;
        var v = await db.Visits.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (v is null) return VisitShared.NotFound;
        return Admin || v.AssignedUserId == user.UserId ? v : Forbidden;
    }

    internal static string Type(string? type) => type switch
    {
        "Instalacion" or "Mantenimiento" or "RetiroEntrega" or "RevisionCotizacion" => type,
        _ when type?.Contains("instal", StringComparison.OrdinalIgnoreCase) == true => "Instalacion",
        _ when type?.Contains("manten", StringComparison.OrdinalIgnoreCase) == true => "Mantenimiento",
        _ when type?.Contains("entrega", StringComparison.OrdinalIgnoreCase) == true ||
            type?.Contains("retiro", StringComparison.OrdinalIgnoreCase) == true => "RetiroEntrega",
        _ => "RevisionCotizacion",
    };

    private static VisitFieldReport? Report(Visit v) => v.FieldReportJson is { } json ? JsonSerializer.Deserialize<VisitFieldReport>(json) : null;

    private Task<IReadOnlyList<FieldVisitDto>> Rows(IReadOnlyList<Visit> visits, CancellationToken ct) =>
        RowsFor(db, directory, visits, ct);

    private static async Task<IReadOnlyList<FieldVisitDto>> RowsFor(IAppDbContext db, IUserDirectory directory, IReadOnlyList<Visit> visits, CancellationToken ct)
    {
        if (visits.Count == 0) return [];
        var cid = visits.Select(v => v.CustomerId).Distinct().ToArray();
        var clients = await db.Customers.IgnoreQueryFilters(["SoftDelete"]).Where(c => cid.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => new { c.Name, c.ContactName, c.Phone, c.PrefersCall, c.AcceptsWhatsApp, c.WhatsAppConsentAt }, ct);
        var ids = visits.Where(v => v.ServiceOrderId.HasValue).Select(v => v.ServiceOrderId!.Value).ToArray();
        var orders = await db.ServiceOrders.Where(o => ids.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => ServiceOrder.FormatCode(o.Number, o.Prefix), ct);
        var people = await directory.GetAsync(visits.Select(v => v.AssignedUserId).Distinct(), ct);
        return visits.Select(v =>
        {
            var report = Report(v);
            var c = clients.GetValueOrDefault(v.CustomerId);
            return new FieldVisitDto(v.Id, v.Code, v.CustomerId, c?.Name ?? "Cliente", v.ContactName ?? c?.ContactName,
                v.ContactPhone ?? c?.Phone, v.AssignedUserId, people.GetValueOrDefault(v.AssignedUserId)?.FullName ?? "Técnico",
                Type(v.VisitType), v.Date, v.Time, v.DurationMinutes, v.Address, v.Reference, v.Latitude, v.Longitude,
                v.Reason, v.CollectBalance, v.Status, v.DepartedAt, v.ArrivedAt ?? v.StartedAt, v.CompletedAt, v.RowVersion,
                v.ServiceOrderId is { } order && orders.TryGetValue(order, out var number) ? number : null,
                report?.SignedBy is not null && report.Absence is null, report?.Paid ?? 0, report is not null, v.ServiceOrderId,
                c?.PrefersCall == true, c?.AcceptsWhatsApp == true, c?.WhatsAppConsentAt != null);
        }).ToArray();
    }

    public async Task<Result<FieldVisitSettings>> Options(CancellationToken ct)
    {
        if (!Active) return Forbidden;
        var prefs = (await Company(ct)).ReadTechnicalPreferences();
        return new FieldVisitSettings(new(prefs.NotifyVisitReschedule, prefs.NotifyVisitReport, prefs.NotifyVisitReminder),
            Checks(prefs), prefs.EffectivePaymentMethods(), Today,
            await db.DeliveryRequirements.OrderBy(r => r.SortOrder)
                .Select(r => new RequirementDto(r.Key, r.Title, r.Description, false)).ToListAsync(ct));
    }

    public async Task<Result<IReadOnlyList<FieldVisitDto>>> List(DateOnly? from, DateOnly? to, Guid? technician, CancellationToken ct)
    {
        var scope = Scope(technician);
        if (scope.IsFailure) return scope.Error!;
        var monday = Today.AddDays(-((int)Today.DayOfWeek + 6) % 7);
        from ??= monday;
        to ??= from.Value.AddDays(6);
        if (to < from || to.Value.DayNumber - from.Value.DayNumber > 90)
            return Error.Validation("visit.range", "El rango de visitas debe ser de hasta 91 días.");
        var visits = await scope.Value.Where(v => v.Date >= from && v.Date <= to).OrderBy(v => v.Date).ThenBy(v => v.Time).ToListAsync(ct);
        return Result.Success(await Rows(visits, ct));
    }

    public async Task<Result<IReadOnlyList<FieldVisitDay>>> Week(DateOnly? start, Guid? technician, CancellationToken ct)
    {
        start ??= Today.AddDays(-((int)Today.DayOfWeek + 6) % 7);
        var scope = Scope(technician);
        if (scope.IsFailure) return scope.Error!;
        var end = start.Value.AddDays(6);
        var counts = await scope.Value.Where(v => v.Date >= start && v.Date <= end && v.Status != VisitStatus.Cancelled)
            .GroupBy(v => v.Date).Select(g => new { Date = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Date, x => x.Count, ct);
        return Result.Success<IReadOnlyList<FieldVisitDay>>(Enumerable.Range(0, 7)
            .Select(i => start.Value.AddDays(i)).Select(day => new FieldVisitDay(day, counts.GetValueOrDefault(day))).ToArray());
    }

    public async Task<Result<IReadOnlyList<FieldVisitDto>>> Upcoming(DateOnly? after, Guid? technician, int limit, CancellationToken ct)
    {
        var scope = Scope(technician);
        if (scope.IsFailure) return scope.Error!;
        var visits = await scope.Value.Where(v => v.Date > (after ?? Today) && v.Status != VisitStatus.Cancelled && v.Status != VisitStatus.Done)
            .OrderBy(v => v.Date).ThenBy(v => v.Time).Take(Math.Clamp(limit, 1, 20)).ToListAsync(ct);
        return Result.Success(await Rows(visits, ct));
    }

    public async Task<Result<FieldVisitDto>> Get(Guid id, CancellationToken ct)
    {
        var found = await Find(id, ct);
        return found.IsFailure ? found.Error! : (await Rows([found.Value], ct))[0];
    }

    public Task<Result<FieldVisitDto>> Schedule(Guid? id, FieldVisitSchedule body, CancellationToken ct) =>
        Active && MaySchedule ? transactions.RunAsync(tenant.CompanyId!.Value, token => SaveSchedule(id, body, token, latitude: body.Latitud, longitude: body.Longitud), ct)
            : Task.FromResult<Result<FieldVisitDto>>(Forbidden);

    public Task<Result<OnSiteCreated>> ScheduleOnSite(OnSiteRequest input, CancellationToken ct)
    {
        if (!Active || !user.HasPermission(Module.Service, PermissionAction.Create))
            return Task.FromResult<Result<OnSiteCreated>>(Forbidden);
        if (input.TipoTrabajo?.Trim().Length is not (>= 3 and <= 80))
            return Task.FromResult<Result<OnSiteCreated>>(Error.Validation("visit.work_type", "Selecciona el tipo de trabajo."));
        return transactions.RunAsync(tenant.CompanyId!.Value, async token =>
        {
            var availability = await Availability(input.TecnicoId, input.Fecha, input.DuracionMinutos, token);
            if (availability.IsFailure) return Result<OnSiteCreated>.Failure(availability.Error!);
            if (!availability.Value.HorasLibres.Contains(input.Hora.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)) ||
                input.Hora.Second != 0)
                return Result<OnSiteCreated>.Failure(Error.Conflict("visit.slot_taken", "Esa hora se ocupó mientras agendabas. Elige otra."));
            if (input.Abono < 0 || input.Abono > (input.ValorEstimado ?? 0))
                return Result<OnSiteCreated>.Failure(Error.Validation("visit.advance", "El abono no puede superar el valor estimado."));
            var details = input.DatosTrabajo ?? [];
            var chosenType = (await ReadOnSiteTypes(token)).FirstOrDefault(t => t.Nombre == input.TipoTrabajo || t.Codigo == input.TipoTrabajo);
            var allowed = chosenType?.Campos.Select(field => field.Clave).ToArray() ?? [];
            if (details.Any(item => !allowed.Contains(item.Key) || item.Value is null || item.Value.Length > 100))
                return Result<OnSiteCreated>.Failure(Error.Validation("visit.work_details", "Revisa los campos del trabajo."));
            var description = input.Descripcion?.Trim() ?? "";
            if (description.Length < 10)
                return Result<OnSiteCreated>.Failure(Error.Validation("visit.description", "Describe el trabajo en al menos 10 caracteres."));
            var type = Type(input.TipoTrabajo);
            if (input.TipoTrabajo.Contains("configur", StringComparison.OrdinalIgnoreCase) ||
                input.TipoTrabajo.Contains("cableado", StringComparison.OrdinalIgnoreCase)) type = "Instalacion";
            var scheduled = await SaveSchedule(null, new FieldVisitSchedule(input.ClienteId, input.Direccion, type, input.Fecha,
                input.Hora, input.DuracionMinutos, input.TecnicoId, input.Contacto, input.Telefono, description,
                (input.ValorEstimado ?? 0) - input.Abono, input.Referencia), token, input.TipoTrabajo.Trim(), input.ValorEstimado, input.Abono, input.Materiales, input.GuardarDireccion, input.Latitud, input.Longitud, chosenType?.Codigo ?? input.TipoTrabajo, details, input.Recordatorio);
            if (scheduled.IsFailure) return Result<OnSiteCreated>.Failure(scheduled.Error!);
            var visit = await db.Visits.SingleAsync(v => v.Id == scheduled.Value.Id, token);
            var row = scheduled.Value;
            string? whatsapp = null;
            if (input.ConfirmarWhatsapp)
            {
                var company = await Company(token);
                whatsapp = WhatsApp(row.Telefono, $"Hola {row.Contacto ?? row.Cliente}. Confirmamos tu servicio de {input.TipoTrabajo.ToLowerInvariant()} con {row.Tecnico} el {row.Fecha:dd/MM/yyyy} a las {row.Hora.ToString("HH:mm")}. {company.Name} · {company.Phone}");
            }
            var reservations = await (from r in db.StockReservations
                join product in db.Products on r.ProductId equals product.Id
                join location in db.Locations on r.LocationId equals location.Id
                where r.ServiceOrderId == visit.ServiceOrderId
                select new OnSiteReserved(product.Name, r.Quantity, location.Name)).ToListAsync(token);
            return Result.Success(new OnSiteCreated(visit.ServiceOrderId!.Value, visit.Id, row.Orden, whatsapp, reservations));
        }, ct);
    }

    private async Task<Result<FieldVisitDto>> SaveSchedule(Guid? id, FieldVisitSchedule body, CancellationToken ct,
        string? onSiteWork = null, decimal? estimate = null, decimal advance = 0, OnSiteMaterial[]? materials = null, string? saveAddress = null, double? latitude = null, double? longitude = null, string? workCode = null, Dictionary<string, string>? workData = null, bool reminder = false)
    {
        Visit? v = null;
        if (id.HasValue)
        {
            var found = await Find(id.Value, ct);
            if (found.IsFailure) return found.Error!;
            v = found.Value;
            if (v.RowVersion != body.RowVersion) return Changed;
            if (v.Status is not (VisitStatus.Pending or VisitStatus.Rescheduled))
                return Error.Conflict("visit.edit", "Solo se puede editar una visita pendiente.");
        }
        if (DateRules.Check(DateField.Visit, body.Fecha, Today) is { } dateError) return dateError;
        if (body.DuracionMinutos is < 15 or > 480 || body.Saldo is < 0 or > 1000000 ||
            body.Tipo is null || !Defaults.ContainsKey(body.Tipo) || body.Descripcion?.Trim().Length is not (>= 3 and <= 300) ||
            body.Contacto?.Length > 120 || body.Telefono?.Length > 40 || body.Referencia?.Length > 200 || body.Ciudad?.Length > 80 || body.Provincia?.Length > 60)
            return Error.Validation("visit.schedule", "Revisa la fecha, el tipo, la descripción, la duración y el saldo.");
        var customer = await db.Customers.Include(c => c.SiteAddresses).SingleOrDefaultAsync(c => c.Id == body.ClienteId, ct);
        if (customer is null || v is not null && v.CustomerId != customer.Id)
            return Error.Validation("visit.customer", "Selecciona un cliente válido.");
        if (!Admin && body.TecnicoId != user.UserId || !await db.Memberships.AnyAsync(m =>
            m.UserId == body.TecnicoId && m.Status == MembershipStatus.Active, ct))
            return Forbidden;
        var address = string.IsNullOrWhiteSpace(body.Direccion) ? customer.Address ?? "" : body.Direccion.Trim();
        if (address.Length is < 1 or > 200) return Error.Validation("visit.address", "Escribe una dirección de hasta 200 caracteres.");
        if (latitude.HasValue != longitude.HasValue || latitude is < -90 or > 90 || longitude is < -180 or > 180)
            return Error.Validation("visit.coordinates", "Revisa las coordenadas del lugar.");
        if (await Overlap(body.TecnicoId, body.Fecha, body.Hora, body.DuracionMinutos, id, ct))
            return Error.Conflict("visit.overlap", "El técnico tiene otra visita que se cruza con ese horario.");
        var addressChanged = v is not null && v.Address != address;
        if (v is null)
        {
            var number = (await db.Visits.IgnoreQueryFilters(["SoftDelete"]).MaxAsync(x => (int?)x.Number, ct) ?? 0) + 1;
            var created = Visit.Create(tenant.CompanyId!.Value, number, customer.Id, address, body.Ciudad?.Trim() ?? customer.City ?? "", body.Provincia?.Trim() ?? EcuadorProvinces.ForCity(body.Ciudad ?? customer.City) ?? "",
                body.Descripcion, body.TecnicoId, body.Fecha, body.Hora, body.Tipo);
            if (created.IsFailure) return created.Error!;
            v = created.Value;
            db.Visits.Add(v);
        }
        else v.UpdateFieldSchedule(address, body.Tipo, body.Descripcion, body.Fecha, body.Hora, body.TecnicoId);
        var orderId = v.ServiceOrderId;
        if (onSiteWork is not null)
        {
            if (await PlanLimits.CheckOrdersAsync(db, v.CompanyId, clock.GetUtcNow(), ct) is { } full) return full;
            var order = ServiceOrder.ScheduleOnSite(v.CompanyId, await EquipmentIntakeService.NextNumber(db, v.CompanyId, ct),
                v.CustomerId, user.UserId!.Value, v.AssignedUserId, onSiteWork, body.Descripcion, estimate, clock.GetUtcNow());
            v.SetOnSiteWork(workCode ?? onSiteWork, workData ?? [], reminder);
            var workshop = (await Company(ct)).ReadTechnicalPreferences();
            order.SetPrefix(workshop.Workshop?.Prefix ?? "ST-");
            order.SetReviewFee(workshop.FeeFor(order.DeviceType));
            order.SetServiceType(workCode ?? onSiteWork);
            var terms = order.SetReceptionTerms(estimate, advance, advance > 0 ? "Efectivo" : null, null);
            if (terms.IsFailure) return terms.Error!;
            db.ServiceOrders.Add(order);
            if (materials is { Length: > 0 })
            {
                var reserved = await ReserveOnSite(v, order, materials, ct);
                if (reserved.IsFailure) return reserved.Error!;
            }
            orderId = order.Id;
        }
        if (!string.IsNullOrWhiteSpace(saveAddress))
        {
            var saved = AddToClient(customer, new SiteAddressInput(saveAddress, address, body.Referencia, latitude, longitude,
                body.Contacto, body.Telefono));
            if (saved.IsFailure) return saved.Error!;
        }
        if (latitude.HasValue || addressChanged) v.SetPlannedLocation(latitude, longitude);
        v.SetFieldDetails(body.DuracionMinutos, body.Referencia, body.Contacto, body.Telefono, body.Saldo, orderId);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Changed; }
        return (await Rows([v], ct))[0];
    }

    private async Task<bool> Overlap(Guid technician, DateOnly day, TimeOnly time, int duration, Guid? id, CancellationToken ct)
    {
        var from = day.AddDays(-1);
        var to = day.AddDays(1);
        var others = await db.Visits.AsNoTracking().Where(v => v.AssignedUserId == technician && v.Id != id &&
            v.Date >= from && v.Date <= to && v.Status != VisitStatus.Cancelled && v.Status != VisitStatus.Done)
            .Select(v => new { v.Date, v.Time, v.DurationMinutes }).ToListAsync(ct);
        var start = day.ToDateTime(time);
        var end = start.AddMinutes(duration);
        return others.Any(v => v.Date.ToDateTime(v.Time) < end && v.Date.ToDateTime(v.Time).AddMinutes(v.DurationMinutes) > start);
    }

    public async Task<Result<FieldVisitResponse>> Move(Guid id, uint version, string action, FieldVisitChange? change,
        FieldVisitVersion? location, CancellationToken ct)
    {
        var found = await Find(id, ct);
        if (found.IsFailure) return found.Error!;
        var visit = found.Value;
        if (visit.RowVersion != version) return Changed;
        var now = clock.GetUtcNow();
        var actor = user.UserId!.Value;
        var previous = visit.Status;
        var comment = change?.Motivo?.Trim();
        Nexo.Domain.Common.Result result;
        switch (action)
        {
            case "salir": result = visit.Depart(now, actor); break;
            case "llegar": result = visit.Arrive(now, actor, location?.Latitud, location?.Longitud); break;
            case "reprogramar":
                if (change?.Fecha is not { } date || change.Hora is not { } time || comment?.Length is not (>= 3 and <= 300))
                    return Error.Validation("visit.reschedule", "Selecciona nueva fecha y hora e indica el motivo.");
                if (DateRules.Check(DateField.Visit, date, Today) is { } dateError) return dateError;
                if (await Overlap(visit.AssignedUserId, date, time, visit.DurationMinutes, id, ct))
                    return Error.Conflict("visit.overlap", "El técnico tiene otra visita que se cruza con ese horario.");

                result = visit.Reschedule(date, time, comment, now, actor);
                if (result.IsSuccess) { visit.ResetFieldTimes(); visit.RecordFieldEvent(VisitStatus.Rescheduled, now, actor, comment, previous); }
                break;
            case "cancelar":
                if (comment?.Length is not (>= 3 and <= 300)) return Error.Validation("visit.cancel", "Indica el motivo de la cancelación.");
                result = visit.Cancel(comment, now, actor);
                if (result.IsSuccess) visit.RecordFieldEvent(VisitStatus.Cancelled, now, actor, comment, previous);
                break;
            default: return Error.Validation("visit.action", "Acción no válida.");
        }
        if (result.IsFailure) return result.Error!;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Changed; }
        var row = (await Rows([visit], ct))[0];
        return new FieldVisitResponse(row, null);
    }

    public async Task<Result<FieldVisitResponse>> Finish(Guid id, FieldVisitFinish body, IReadOnlyList<FieldVisitImage> files, CancellationToken ct)
    {
        var found = await Find(id, ct);
        if (found.IsFailure) return found.Error!;
        var visit = found.Value;
        if (visit.RowVersion != body.RowVersion) return Changed;
        if (visit.Status != VisitStatus.Started)
            return Error.Conflict("visit.finish", "Registra la llegada antes de finalizar la visita.");
        if (await db.OrderMaterials.AnyAsync(m => m.VisitId == id && !m.Confirmed, ct))
            return Error.Conflict("visit.drafts", "Confirma o retira los materiales pendientes antes de finalizar la visita.");
        // La firma siempre se guarda: sin espacio solo se rechazan las fotos.
        if (await PlanLimits.CheckStorageAsync(db, visit.CompanyId, files.Where(f => !f.Signature).Sum(f => (long)f.Payload.Bytes.Length), ct) is { } noSpace) return noSpace;
        var now = clock.GetUtcNow();
        var prefs = (await Company(ct)).ReadTechnicalPreferences();
        var checklists = Checks(prefs);
        var allowed = checklists.GetValueOrDefault(Type(visit.VisitType)) ?? new VisitChecklist([], false);
        if (body.Cobrado > 0 && !prefs.EffectivePaymentMethods().Contains(body.FormaPago ?? "") ||
            body.FirmadoPor?.Length > 120 || body.MotivoAusencia?.Length > 300 || body.Velocidad?.Length > 80)
            return Error.Validation("visit.finish_data", "Revisa la forma de pago, el firmante y el motivo de ausencia.");
        var checks = allowed.Checks.Select(text => new VisitVerification(text,
            body.Verificaciones?.Any(c => c.Text == text && c.Ok) == true)).ToArray();
        var absence = string.IsNullOrWhiteSpace(body.MotivoAusencia) ? null : body.MotivoAusencia.Trim();
        var report = new VisitFieldReport(body.Trabajo?.Trim() ?? "", checks, allowed.Speed ? body.Velocidad : null, body.Cobrado,
            body.Cobrado > 0 ? body.FormaPago : null, absence is null ? body.FirmadoPor?.Trim() : null, absence, now, absence is null ? body.Cedula?.Trim() : null);
        var attachments = files.Where(f => !f.Signature || absence is null).Select((f, index) => VisitAttachment.FieldFile(
            visit.CompanyId, f.Signature ? "Firma del cliente" : $"Foto {index + 1}", f.Payload.Mime, f.Payload.Bytes, f.Signature, now, user.UserId!.Value)).ToArray();
        if (body.Entregar)
        {
            if (Type(visit.VisitType) != "RetiroEntrega" || visit.ServiceOrderId == null)
                return Error.Validation("visit.delivery", "Selecciona una visita de entrega vinculada a una orden.");
            if (!user.HasPermission(Module.Service, PermissionAction.Deliver)) return Forbidden;
            if (absence != null || body.Cedula is not { Length: 10 } || !body.Cedula.All(char.IsAsciiDigit))
                return Error.Validation("visit.recipient", "La entrega requiere firma y cédula de 10 dígitos.");
        }
        if (visit.ServiceOrderId is { } linkedId)
        {
            var linked = await db.ServiceOrders.SingleOrDefaultAsync(o => o.Id == linkedId, ct);
            if (linked is null) return Error.Conflict("visit.order", "No se encontró la orden vinculada.");
            var applied = linked.ApplyFieldVisit(report.Work, body.Entregar ? 0 : report.Paid, report.Payment, user.UserId!.Value, now);
            if (applied.IsFailure) return applied.Error!;
            linked.AddAttachment($"Informe de visita {visit.Code}", $"/api/visitas/{visit.Id}/informe", user.UserId!.Value, now);
            foreach (var photo in attachments.Where(f => !f.IsSignature))
                linked.AddAttachment(photo.FileName, $"/api/visitas/{visit.Id}/archivos/{photo.Id}", user.UserId!.Value, now);
        }
        var result = visit.FinishField(report, attachments, now, user.UserId!.Value);
        if (result.IsFailure) return result.Error!;
        try
        {
            if (body.Entregar)
            {
                // El handler guarda conjuntamente los cambios de visita, orden, firma e inventario.
                var command = new DeliverServiceOrderCommand(body.Requisitos ?? [], report.SignedBy!, body.Cedula!,
                    DeliveryPayment.PaidAtCashier, $"Entrega en visita {visit.Code}", body.FormaPago, body.Cobrado,
                    files.Single(f => f.Signature).Payload.Bytes) { OrderId = visit.ServiceOrderId!.Value };
                var delivered = await delivery.Handle(command, ct);
                if (delivered.IsFailure) return delivered.Error!;
            }
            else await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException) { return Changed; }
        return new FieldVisitResponse((await Rows([visit], ct))[0], null);
    }

    public async Task<Result<FieldVisitDocument>> Document(Guid id, CancellationToken ct)
    {
        var found = await Find(id, ct);
        if (found.IsFailure) return found.Error!;
        return await BuildDocument(db, directory, store, found.Value, ct);
    }

    public static async Task<Result<FieldVisitDocument>> BuildDocument(IAppDbContext db, IUserDirectory directory, IFileStore store, Visit visit, CancellationToken ct)
    {
        var id = visit.Id;
        if (Report(visit) is not { } report)
            return Error.NotFound("visit.report", "La visita todavía no tiene un informe.");
        var stored = await db.Visits.AsNoTracking().Where(v => v.Id == id).SelectMany(v => v.Attachments)
            .Where(f => f.Content != null || f.StorageKey != null).OrderBy(f => f.At).ThenBy(f => f.Id).ToListAsync(ct);
        var files = new List<VisitFile>(stored.Count);
        foreach (var file in stored) files.Add(new((await store.LoadAsync(file.Content, file.StorageKey, ct))!, file.Mime, file.IsSignature));
        var company = await db.Companies.SingleAsync(c => c.Id == visit.CompanyId, ct);
        var row = (await RowsFor(db, directory, [visit], ct))[0];
        var label = row.Tipo switch { "Instalacion" => "Instalación", "RetiroEntrega" => "Retiro / entrega", "RevisionCotizacion" => "Revisión para cotizar", _ => "Mantenimiento" };
        var lines = await (from material in db.OrderMaterials.AsNoTracking()
                           where material.VisitId == id && material.CompanyId == visit.CompanyId && material.Confirmed
                           join product in db.Products on material.ProductId equals product.Id into products
                           from product in products.DefaultIfEmpty()
                           orderby material.Id
                           select new ReportMaterial(material.Quantity, product == null ? material.Description : product.Name, material.Charged ? material.UnitPrice : null)).ToListAsync(ct);
        var warranty = await db.ServiceOrders.Where(o => o.Id == visit.ServiceOrderId && o.CompanyId == visit.CompanyId)
            .Select(o => o.WarrantyUntil).SingleOrDefaultAsync(ct);
        return new FieldVisitDocument(company.Name, label, row, report, files, lines,
            company.TaxId, company.Address ?? company.City, company.Phone, company.LogoImage, company.LogoInitials, warranty);
    }

    public async Task<Result<VisitFile>> File(Guid id, Guid attachment, CancellationToken ct)
    {
        var visit = await Find(id, ct);
        if (visit.IsFailure) return visit.Error!;
        var file = await db.Visits.AsNoTracking().Where(v => v.Id == id).SelectMany(v => v.Attachments)
            .FirstOrDefaultAsync(f => f.Id == attachment, ct);
        if (file is null || await store.LoadAsync(file.Content, file.StorageKey, ct) is not { } content)
            return Error.NotFound("visit.file", "No encontramos ese archivo.");
        return new VisitFile(content, file.Mime, file.IsSignature);
    }

    private static string? WhatsApp(string? phone, string message)
    {
        var digits = string.Concat((phone ?? "").Where(char.IsAsciiDigit));
        if (digits.Length == 10 && digits[0] == '0') digits = "593" + digits[1..];
        return digits.Length == 12 && digits.StartsWith("593", StringComparison.Ordinal)
            ? "https://wa.me/" + digits + "?text=" + Uri.EscapeDataString(message) : null;
    }
}
