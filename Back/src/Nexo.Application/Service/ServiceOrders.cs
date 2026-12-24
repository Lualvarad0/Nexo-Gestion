using Nexo.Domain.Inventory;
using Nexo.Domain.Catalog;
using Nexo.Domain.Purchasing;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Common;
using Nexo.Domain.Customers;
using Nexo.Domain.Identity;
using Nexo.Domain.Service;

namespace Nexo.Application.Service;

public sealed record ServiceOrderListItem(
    Guid Id, string Code, string DeviceType, string Brand, string Model, string SerialNumber, Guid CustomerId, string CustomerName,
    Guid TechnicianId, string TechnicianName, ServiceOrderStatus Status, DateTimeOffset ReceivedAt, DateTimeOffset? DeliveredAt);

public sealed record ServiceSummary(
    int InProcess, int ReadyForDelivery, int DeliveredThisMonth, int MyOpen, int MyReady,
    IReadOnlyDictionary<ServiceOrderStatus, int> ByStatus, IReadOnlyList<ServiceOrderListItem> MyOrders);

public sealed record PersonRef(Guid Id, string Name);

public sealed record NoteDto(string Text, DateTimeOffset At, string By);

public sealed record StatusChangeDto(ServiceOrderStatus Status, DateTimeOffset At, string By);

public sealed record PartDto(Guid Id, Guid? ProductId, string Code, string Name, decimal Quantity,
    bool Labor, decimal UnitPrice, decimal Amount, decimal Available, DateOnly? Expected, bool Confirmed);

public sealed record AttachmentDto(Guid Id, string FileName, DateTimeOffset At, string By);

public sealed record RequirementDto(string Key, string Title, string Description, bool Done);

public sealed record CustomerDto(Guid Id, string Name, string IdNumber, string? Phone, string? Email, string? City,
    bool AcceptsWhatsApp, bool ConsentAnswered, bool PrefersCall, string[] Receivers, string[] ApproverEmails);

public sealed record PreviousService(Guid Id, string Code, DateTimeOffset ReceivedAt, string PaymentState);
public sealed record IntakePhoto(Guid Id, string Label);
public sealed record ServiceOrderDetail(
    Guid Id, string Code, ServiceOrderStatus Status, ServiceOrderStatus? NextStatus, CustomerDto Customer,
    string DeviceType, string Brand, string Model, string SerialNumber, string Accessories, string Condition, string ReportedIssue,
    DateTimeOffset ReceivedAt, PersonRef ReceivedBy, PersonRef Technician, string Diagnosis, string WorkPerformed, decimal ServiceCost,
    DateTimeOffset? ReadyAt, DateTimeOffset? DeliveredAt, PersonRef? DeliveredBy, string? ReceiverName, string? ReceiverIdNumber,
    DeliveryPayment? Payment, string? DeliveryNote, IReadOnlyList<NoteDto> Notes, IReadOnlyList<StatusChangeDto> StatusChanges,
    IReadOnlyList<PartDto> Parts, IReadOnlyList<AttachmentDto> Attachments, IReadOnlyList<RequirementDto> Requirements,
    decimal? EstimatedCost, decimal AdvancePaid, string? AdvanceMethod, string? Observations, decimal ServiceValue, decimal Balance, decimal? ReviewFee, bool CanEditLines,
    QuoteTotals Totals, string QuoteState, QuoteVersion[] Versions, Guid? QuoteToken, OrderEvent[] Activity,
    DateOnly? Promised, IntakePriority Priority, string? CancellationReason, bool WaitingForParts, uint Revision,
    DateTimeOffset? OpenedAt, DateOnly? WarrantyUntil, string[] Steps, IReadOnlyList<string> PaymentMethods,
    string? Method, decimal? ReceivedAmount, bool HasSignature,
    DateTimeOffset CustomerSince, PreviousService[] Previous, IntakePhoto[] Photos, bool HasSecret, bool NoticePending);

public sealed record ListServiceOrdersQuery(string? Search, ServiceOrderStatus? Status, Guid? TechnicianId, bool Mine, string? Serial);

public sealed record GetServiceSummaryQuery;

public sealed record GetServiceOrderQuery(Guid Id);

public sealed record NewCustomerInput(string Name, string IdNumber, PersonType PersonType, string? Phone, string? Email, string? City);

public sealed record ReceiveEquipmentCommand(
    Guid? CustomerId, NewCustomerInput? NewCustomer, string DeviceType, string Brand, string Model, string SerialNumber,
    string? Accessories, string? Condition, string ReportedIssue, Guid TechnicianId, Guid? BranchId,
    decimal? EstimatedCost = null, decimal? AdvancePaid = null, string? AdvanceMethod = null, string? Observations = null);

public sealed record UpdateServiceWorkCommand(string Diagnosis, string WorkPerformed, decimal ServiceCost)
{
    public Guid OrderId { get; init; }
}

public sealed record AdvanceServiceOrderCommand(ServiceOrderStatus Status, bool Approve = false,
    string? Reject = null, bool? Waiting = null, uint? Revision = null)
{
    public Guid OrderId { get; init; }
}

public enum NoteVisibility { Interna, VisibleAlCliente }

public sealed record AddServiceNoteCommand(string Text, NoteVisibility Visibility = NoteVisibility.Interna, bool Call = false)
{
    public Guid OrderId { get; init; }
}

public sealed record SendServicePickupReminderCommand(Guid OrderId);

internal sealed class SendServicePickupReminderHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, IEmailSender email, TimeProvider clock)
    : IHandler<SendServicePickupReminderCommand, Done>
{
    public async Task<Result<Done>> Handle(SendServicePickupReminderCommand request, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId || user.UserId is not { } actor) return Guard.NoCompany;
        var order = await db.ServiceOrders.SingleOrDefaultAsync(o => o.Id == request.OrderId, ct);
        if (order is null) return Error.NotFound("service.not_found", "No encontramos la orden.");
        if (order.Status != ServiceOrderStatus.ReadyForDelivery)
            return Error.Conflict("service.not_ready", "El equipo debe estar listo y pendiente de retiro.");
        var customer = await db.Customers.IgnoreQueryFilters(["SoftDelete"]).SingleOrDefaultAsync(c => c.Id == order.CustomerId, ct);
        if (customer is null || string.IsNullOrWhiteSpace(customer.Email))
            return Error.Validation("service.customer_email", "El cliente no tiene un correo registrado.");
        var company = await db.Companies.SingleAsync(c => c.Id == companyId, ct);
        var template = company.ReadTechnicalPreferences().EffectiveReminder();
        var values = new Dictionary<string, string>
        {
            ["cliente"] = customer.Name, ["equipo"] = string.Join(" ", new[] { order.DeviceType, order.Brand, order.Model }.Where(v => !string.IsNullOrWhiteSpace(v))),
            ["orden"] = order.Code, ["empresa"] = company.Name,
        };
        string Render(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"[{](cliente|equipo|orden|empresa)[}]", m => values[m.Groups[1].Value]);
        var subject = Render(template.Subject).Replace("\r", " ").Replace("\n", " ");
        try
        {
            await email.SendAsync(new EmailMessage(customer.Email, subject, subject, [.. Render(template.Body).Split('\n')])
            {
                Brand = new EmailBrand(company.Name, company.LogoInitials, company.LogoBackground)
                {
                    Logo = company.LogoImage,
                    LogoContentType = company.LogoContentType,
                },
                Preheader = $"{order.Code} · Equipo listo para retiro",
                Footnote = string.Join(" · ", new[] { company.Address, company.City, company.Phone }
                    .Where(value => !string.IsNullOrWhiteSpace(value))),
                PropagateFailure = true,
            }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Error.Conflict("service.reminder_failed", "No pudimos enviar el recordatorio por correo.");
        }
        var note = order.AddNote("Recordatorio de retiro enviado por correo.", actor, clock.GetUtcNow(), channel: "Correo · enviado");
        return await ServiceShared.SaveAsync(db, note, ct);
    }
}

public sealed record AddServicePartCommand(Guid? ProductId, decimal Quantity, string? Description = null, decimal? UnitPrice = null, bool Labor = false, Guid? Step = null, Guid? Remove = null)
{
    public Guid OrderId { get; init; }
}

public sealed record AddServiceAttachmentCommand(string FileName)
{
    public Guid OrderId { get; init; }
}

public sealed record SetServiceCheckCommand(bool Done)
{
    public Guid OrderId { get; init; }
    public string Key { get; init; } = "";
}

public sealed record DeliverServiceOrderCommand(
    IReadOnlyList<string> CheckedKeys, string ReceiverName, string ReceiverIdNumber, DeliveryPayment Payment, string? Note,
    string? Method = null, decimal? Amount = null, byte[]? Signature = null)
{
    public Guid OrderId { get; init; }
}

public sealed record ServiceFormOptionsQuery;

public sealed record ServiceFormOptions(
    IReadOnlyList<PersonRef> Technicians, IReadOnlyList<CustomerDto> Customers, IReadOnlyList<PartOption> Parts,
    IReadOnlyList<RequirementDto> DeliveryRequirements);

public sealed record PartOption(Guid Id, string Code, string Name, string Category);

internal static class ServiceShared
{
    public static async Task<Nexo.Domain.Platform.Pricing> PricingFor(IAppDbContext db, ServiceOrder order, CancellationToken ct) =>
        (await db.Companies.SingleAsync(c => c.Id == order.CompanyId, ct)).ReadTechnicalPreferences().PricePolicy();

    public static Error NotFound => Error.NotFound("service.not_found", "No encontramos la orden de servicio.");

    public static async Task<Result<ServiceOrder>> LoadAsync(IAppDbContext db, Guid id, CancellationToken ct)
    {
        var order = await db.ServiceOrders
            .Include(o => o.Notes).Include(o => o.StatusChanges).Include(o => o.Parts)
            .Include(o => o.Attachments).Include(o => o.Checks)
            .FirstOrDefaultAsync(o => o.Id == id, ct);
        return order is null ? NotFound : order;
    }

    public static async Task<Dictionary<Guid, string>> NamesAsync(IUserDirectory users, IEnumerable<Guid> ids, CancellationToken ct) =>
        (await users.GetAsync(ids.Distinct(), ct)).ToDictionary(kv => kv.Key, kv => kv.Value.FullName);

    public static string Name(this Dictionary<Guid, string> names, Guid id) => names.TryGetValue(id, out var n) ? n : "Usuario";

    public static async Task<IReadOnlyList<ServiceOrderListItem>> ToListItemsAsync(IAppDbContext db, IUserDirectory users,
        IReadOnlyList<ServiceOrder> orders, CancellationToken ct)
    {
        var customerIds = orders.Select(o => o.CustomerId).Distinct().ToList();
        var customers = await db.Customers.IgnoreQueryFilters(["SoftDelete"]).Where(c => customerIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var names = await NamesAsync(users, orders.Select(o => o.TechnicianUserId), ct);
        return [.. orders.Select(o => new ServiceOrderListItem(o.Id, o.Code, o.DeviceType, o.Brand, o.Model, o.SerialNumber, o.CustomerId,
            customers.GetValueOrDefault(o.CustomerId, "Cliente"), o.TechnicianUserId, names.Name(o.TechnicianUserId), o.Status,
            o.ReceivedAt, o.DeliveredAt))];
    }

    public static CustomerDto ToDto(this Customer c) => new(c.Id, c.Name, c.IdNumber, c.Phone, c.Email, c.City,
        c.AcceptsWhatsApp, c.WhatsAppConsentAt.HasValue, c.PrefersCall,
        [.. c.Contacts.Where(x => x.Role == CustomerContactRole.RecibeEquipos).Select(x => x.Name)],
        [.. c.Contacts.Where(x => x.Role == CustomerContactRole.ApruebaPresupuestos && !string.IsNullOrWhiteSpace(x.Email))
            .Select(x => x.Email!).Distinct(StringComparer.OrdinalIgnoreCase)]);

    public static async Task<Result<Done>> SaveAsync(IAppDbContext db, Result result, CancellationToken ct)
    {
        if (result.IsFailure) return result.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class ListServiceOrdersHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, IUserDirectory users)
    : IHandler<ListServiceOrdersQuery, IReadOnlyList<ServiceOrderListItem>>
{
    public async Task<Result<IReadOnlyList<ServiceOrderListItem>>> Handle(ListServiceOrdersQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var query = db.ServiceOrders.AsNoTracking();
        if (q.Status is { } status) query = query.Where(o => o.Status == status);
        if (q.TechnicianId is { } tech) query = query.Where(o => o.TechnicianUserId == tech);
        if (q.Mine && user.UserId is { } me) query = query.Where(o => o.TechnicianUserId == me);
        if (!string.IsNullOrWhiteSpace(q.Serial))
        {
            var serial = q.Serial.Trim().ToLower();
            query = query.Where(o => o.SerialNumber.ToLower().Contains(serial));
        }
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim().ToLower();
            var customerIds = db.Customers.Where(c => c.Name.ToLower().Contains(term)).Select(c => c.Id);
            var number = term.StartsWith("st-", StringComparison.Ordinal) ? term[3..] : term;
            query = query.Where(o => o.SerialNumber.ToLower().Contains(term) || o.Brand.ToLower().Contains(term) ||
                                     o.Model.ToLower().Contains(term) || o.Number.ToString().Contains(number) ||
                                     customerIds.Contains(o.CustomerId));
        }

        var orders = await query.OrderByDescending(o => o.ReceivedAt).Take(500).ToListAsync(ct);
        return Result.Success(await ServiceShared.ToListItemsAsync(db, users, orders, ct));
    }
}

internal sealed class GetServiceSummaryHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, IUserDirectory users,
    TimeProvider clock) : IHandler<GetServiceSummaryQuery, ServiceSummary>
{
    public async Task<Result<ServiceSummary>> Handle(GetServiceSummaryQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var byStatus = await db.ServiceOrders.GroupBy(o => o.Status).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        foreach (var s in Enum.GetValues<ServiceOrderStatus>()) byStatus.TryAdd(s, 0);

        var now = clock.GetUtcNow();
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var deliveredThisMonth = await db.ServiceOrders.CountAsync(o => o.DeliveredAt >= monthStart, ct);
        var me = user.UserId ?? Guid.Empty;
        var mine = await db.ServiceOrders.AsNoTracking()
            .Where(o => o.TechnicianUserId == me && o.Status != ServiceOrderStatus.Delivered)
            .OrderBy(o => o.ReceivedAt).ToListAsync(ct);

        return new ServiceSummary(
            byStatus.Where(kv => kv.Key != ServiceOrderStatus.Delivered).Sum(kv => kv.Value),
            byStatus[ServiceOrderStatus.ReadyForDelivery], deliveredThisMonth,
            mine.Count, mine.Count(o => o.Status == ServiceOrderStatus.ReadyForDelivery),
            byStatus, await ServiceShared.ToListItemsAsync(db, users, mine, ct));
    }
}

internal sealed class GetServiceOrderHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, Inventory.InventoryAccess access)
    : IHandler<GetServiceOrderQuery, ServiceOrderDetail>
{
    public async Task<Result<ServiceOrderDetail>> Handle(GetServiceOrderQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var loaded = await ServiceShared.LoadAsync(db, q.Id, ct);
        if (loaded.IsFailure) return loaded.Error!;
        var o = loaded.Value;

        var customer = await db.Customers.IgnoreQueryFilters(["SoftDelete"]).Include(x => x.Contacts).FirstAsync(c => c.Id == o.CustomerId, ct);
        var productIds = o.Parts.Select(p => p.ProductId).ToList();
        var products = await db.Products.IgnoreQueryFilters(["SoftDelete"]).Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => (p.Code, p.Name), ct);
        var levels = await (from level in db.StockLevels
            join location in db.Locations on level.LocationId equals location.Id
            where productIds.Contains(level.ProductId) && location.IsActive &&
                (location.Type != Nexo.Domain.Platform.LocationType.TechnicianKit || db.OrderMaterials.Any(m => m.ServiceOrderId == o.Id && m.LocationId == location.Id))
            select level).ToListAsync(ct);
        var reservations = await db.StockReservations.Where(r => r.ServiceOrderId == o.Id && r.Status == ReservationStatus.Active).ToListAsync(ct);
        var arrivals = await db.PurchaseOrders.Where(p => p.Status == PurchaseOrderStatus.Sent || p.Status == PurchaseOrderStatus.PartiallyReceived)
            .SelectMany(p => p.Lines.Where(l => productIds.Contains(l.ProductId) && l.Received < l.Quantity),
                (p,l) => new { l.ProductId, p.LocationId, p.ExpectedOn }).ToListAsync(ct);
        PartDto Line(OrderMaterial line)
        {
            var product = products.GetValueOrDefault(line.ProductId ?? Guid.Empty);
            var available = levels.Where(x => x.ProductId == line.ProductId && (line.LocationId == null || line.LocationId == x.LocationId)).Sum(x => x.Available)
                + reservations.Where(x => x.ProductId == line.ProductId && (line.LocationId == null || line.LocationId == x.LocationId)).Sum(x => x.Quantity);
            var expected = arrivals.Where(x => x.ProductId == line.ProductId && (line.LocationId == null || line.LocationId == x.LocationId)).Min(x => x.ExpectedOn);
            return new(line.Id, line.ProductId, product.Code ?? "", line.Description.Length > 0 ? line.Description : product.Name ?? "Repuesto",
                line.Quantity, line.Labor, line.UnitPrice, line.TotalPrice, available, expected, line.Confirmed);
        }
        var requirements = await db.DeliveryRequirements.OrderBy(r => r.SortOrder).ToListAsync(ct);

        var people = new[] { o.ReceivedByUserId, o.TechnicianUserId }
            .Concat(o.Notes.Select(n => n.ByUserId)).Concat(o.StatusChanges.Select(s => s.ByUserId))
            .Concat(o.Attachments.Select(a => a.ByUserId));
        if (o.DeliveredByUserId is { } deliveredBy) people = people.Append(deliveredBy);
        var names = await ServiceShared.NamesAsync(users, people, ct);
        PersonRef Ref(Guid id) => new(id, names.Name(id));

        var intake = await db.ServiceIntakes.SingleOrDefaultAsync(x => x.OrderId == o.Id, ct);
        var earlier = await db.ServiceOrders.AsNoTracking().Where(x => x.CustomerId == o.CustomerId && x.ReceivedAt < o.ReceivedAt &&
            x.CancellationReason == null).OrderByDescending(x => x.ReceivedAt)
            .Select(x => new { x.Id, x.Number, x.Prefix, x.ReceivedAt, x.Payment, x.AdvancePaid, x.ServiceCost, x.MaterialsCharged }).ToListAsync(ct);
        var previous = earlier.Select(x => new PreviousService(x.Id, ServiceOrder.FormatCode(x.Number, x.Prefix), x.ReceivedAt,
            x.Payment == DeliveryPayment.Warranty ? "Garantía" : x.Payment == DeliveryPayment.PaidAtCashier ||
            x.AdvancePaid > 0 && x.AdvancePaid >= x.ServiceCost + x.MaterialsCharged ? "Pagada" :
            x.AdvancePaid > 0 ? "Abonada" : "Sin pago registrado")).ToArray();
        var photos = await db.ServiceIntakeImages.AsNoTracking().Where(x => x.OrderId == o.Id && !x.IsSignature)
            .OrderBy(x => x.Sort).Select(x => new IntakePhoto(x.Id, x.Label)).ToArrayAsync(ct);
        var hasSecret = !o.IsClosed && await db.ServiceEquipmentSecrets.AnyAsync(x => x.OrderId == o.Id &&
            x.ErasedAt == null && x.Ciphertext != null, ct);
        var lines = o.Parts.OrderBy(p => p.Id).Select(Line).ToArray();
        var versions = o.Versions();
        var totals = o.CalculateQuote(o.QuotePolicy(await ServiceShared.PricingFor(db, o, ct)));
        var canEdit = !o.IsClosed && access.CanUseMaterials && (access.CanUseAnyOrder || o.TechnicianUserId == access.UserId);
        return new ServiceOrderDetail(
            o.Id, o.Code, o.Status, o.NextStatus, customer.ToDto(), o.DeviceType, o.Brand, o.Model, o.SerialNumber, o.Accessories,
            o.Condition, o.ReportedIssue, o.ReceivedAt, Ref(o.ReceivedByUserId), Ref(o.TechnicianUserId), o.Diagnosis, o.WorkPerformed,
            o.ServiceCost, o.ReadyAt, o.DeliveredAt, o.DeliveredByUserId is { } d ? Ref(d) : null, string.IsNullOrWhiteSpace(o.ReceiverName) && o.DeliveredAt.HasValue ? customer.Name : o.ReceiverName, o.ReceiverIdNumber,
            o.Payment, o.DeliveryNote,
            [.. o.Notes.OrderBy(n => n.At).Select(n => new NoteDto(n.Text, n.At, names.Name(n.ByUserId)))],
            [.. o.StatusChanges.OrderBy(s => s.At).Select(s => new StatusChangeDto(s.Status, s.At, names.Name(s.ByUserId)))],
            lines,
            [.. o.Attachments.OrderBy(a => a.At).Select(a => new AttachmentDto(a.Id, a.FileName, a.At, names.Name(a.ByUserId)))],
            [.. requirements.Select(r => new RequirementDto(r.Key, r.Title, r.Description, o.Checks.Any(c => c.Key == r.Key)))],
            o.EstimatedCost, o.AdvancePaid, o.AdvanceMethod, o.Observations, totals.Total, totals.Balance, o.ReviewFee, canEdit,
            totals, o.QuoteState ?? "Borrador", versions, canEdit && o.QuoteState == "Enviado" ? o.QuoteToken : null,
            await OrderActivity.Read(db, o, names, totals, lines, ct),
            intake?.EstimatedDelivery ?? o.LegacyPromise, intake?.Priority ?? o.LegacyPriority, o.CancellationReason, o.WaitingForParts, o.RowVersion,
            o.QuoteOpenedAt, o.WarrantyUntil, [.. o.Checks.Select(x => x.Key)],
            (await db.Companies.SingleAsync(x => x.Id == o.CompanyId, ct)).ReadTechnicalPreferences().EffectivePaymentMethods(),
            o.BoardPaymentMethod, o.ReceivedAmount, o.DeliverySignature != null, customer.CreatedAt, previous, photos, hasSecret,
            await db.OrderNotices.AnyAsync(n => n.OrderId == o.Id && n.Completed == null, ct));
    }
}

internal sealed class ServiceFormOptionsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users)
    : IHandler<ServiceFormOptionsQuery, ServiceFormOptions>
{
    private static readonly CompanyRole[] TechnicianRoles = [CompanyRole.Technician, CompanyRole.Supervisor];

    public async Task<Result<ServiceFormOptions>> Handle(ServiceFormOptionsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var techIds = await db.Memberships
            .Where(m => TechnicianRoles.Contains(m.Role) && m.Status == MembershipStatus.Active)
            .Select(m => m.UserId).ToListAsync(ct);
        var techs = (await users.GetAsync(techIds, ct)).Values.OrderBy(u => u.FullName).Select(u => new PersonRef(u.Id, u.FullName));
        var customers = await db.Customers.Where(c => c.Segment != CustomerSegment.Inactive).OrderBy(c => c.Name).ToListAsync(ct);
        var parts = await db.Products.Where(p => p.IsActive && p.Kind != ItemKind.Tool)
            .OrderBy(p => p.Kind == ItemKind.SaleProduct ? 1 : 0).ThenBy(p => p.Name)
            .Select(p => new PartOption(p.Id, p.Code, p.Name, p.Category)).ToListAsync(ct);
        var requirements = await db.DeliveryRequirements.OrderBy(r => r.SortOrder)
            .Select(r => new RequirementDto(r.Key, r.Title, r.Description, false)).ToListAsync(ct);
        return new ServiceFormOptions([.. techs], [.. customers.Select(c => c.ToDto())], parts, requirements);
    }
}

internal sealed class ReceiveEquipmentValidator : AbstractValidator<ReceiveEquipmentCommand>
{
    public ReceiveEquipmentValidator()
    {
        RuleFor(x => x).Must(x => x.CustomerId is not null || x.NewCustomer is not null)
            .WithName("customerId").WithMessage("Selecciona el cliente.");
        RuleFor(x => x.DeviceType).NotEmpty().WithMessage("Selecciona el tipo de equipo.").MaximumLength(60);
        RuleFor(x => x.Brand).MaximumLength(60);
        RuleFor(x => x.Model).MaximumLength(80);
        RuleFor(x => x.SerialNumber).MaximumLength(60);
        RuleFor(x => x.ReportedIssue).NotEmpty().WithMessage("Describe el problema reportado por el cliente.").MaximumLength(1000);
        RuleFor(x => x.TechnicianId).NotEmpty().WithMessage("Selecciona el técnico asignado.");
        When(x => x.NewCustomer is not null, () =>
        {
            RuleFor(x => x.NewCustomer!.Name).NotEmpty().WithMessage("Escribe el nombre del cliente.");
            RuleFor(x => x.NewCustomer!.IdNumber).NotEmpty().WithMessage("Escribe la cédula o RUC del cliente.")
                .Must(id => id != null && CustomerIdentification.ValidLocal(id.Trim())).WithMessage("Revisa la cédula o el RUC.");
            RuleFor(x => x.NewCustomer!.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.NewCustomer!.Email))
                .WithMessage("El correo no es válido.");
        });
    }
}

internal sealed class ReceiveEquipmentHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, TimeProvider clock, IIntakeTransaction transactions)
    : IHandler<ReceiveEquipmentCommand, ServiceOrderListItem>
{
    public Task<Result<ServiceOrderListItem>> Handle(ReceiveEquipmentCommand c, CancellationToken ct) =>
        tenant.CompanyId is { } company && user.UserId is { } actor
            ? transactions.RunAsync(company, token => Receive(c, company, actor, token), ct)
            : Task.FromResult<Result<ServiceOrderListItem>>(Guard.NoCompany);

    private async Task<Result<ServiceOrderListItem>> Receive(ReceiveEquipmentCommand c, Guid companyId, Guid me, CancellationToken ct)
    {

        var isTechnician = await db.Memberships.AnyAsync(m => m.UserId == c.TechnicianId && m.Status == MembershipStatus.Active, ct);
        if (!isTechnician) return Error.Validation("service.technician_invalid", "El técnico seleccionado no pertenece a la empresa.");

        Customer customer;
        if (c.CustomerId is { } customerId)
        {
            var existing = await db.Customers.FirstOrDefaultAsync(x => x.Id == customerId && x.Segment != CustomerSegment.Inactive, ct);
            if (existing is null) return Error.NotFound("customer.not_found", "No encontramos el cliente.");
            customer = existing;
        }
        else
        {
            var n = c.NewCustomer!;
            if (n.IdNumber.Trim() != CustomerIdentification.FinalNumber && await db.Customers.AnyAsync(x => x.IdNumber == n.IdNumber.Trim(), ct))
                return Error.Conflict("customer.id_taken", "Ya existe un cliente con esa cédula o RUC.");
            customer = Customer.Create(n.Name, n.IdNumber, n.PersonType, n.City, null, n.Phone, n.Email, null);
            db.Customers.Add(customer);
        }

        if (await PlanLimits.CheckOrdersAsync(db, companyId, clock.GetUtcNow(), ct) is { } full) return full;
        var number = await EquipmentIntakeService.NextNumber(db, companyId, ct);
        var order = ServiceOrder.Receive(companyId, number, customer.Id, c.BranchId, c.DeviceType, c.Brand, c.Model, c.SerialNumber,
            c.Accessories ?? "", c.Condition ?? "", c.ReportedIssue, me, c.TechnicianId, clock.GetUtcNow());
        var company = await db.Companies.AsNoTracking().SingleAsync(c => c.Id == companyId, ct);
        var preferences = company.ReadTechnicalPreferences();
        if (c.AdvancePaid > 0 && !preferences.EffectivePaymentMethods().Contains(c.AdvanceMethod?.Trim() ?? "Efectivo"))
            return Error.Validation("service.payment_method", "Elige una forma de pago habilitada por tu empresa.");
        var terms = order.SetReceptionTerms(c.EstimatedCost, c.AdvancePaid ?? 0, c.AdvanceMethod, c.Observations);
        if (terms.IsFailure) return terms.Error!;
        order.SetPrefix(preferences.Workshop?.Prefix ?? "ST-");
        order.SetReviewFee(preferences.FeeFor(c.DeviceType));
        db.ServiceOrders.Add(order);
        await db.SaveChangesAsync(ct);

        return new ServiceOrderListItem(order.Id, order.Code, order.DeviceType, order.Brand, order.Model, order.SerialNumber, customer.Id,
            customer.Name, order.TechnicianUserId, "", order.Status, order.ReceivedAt, null);
    }
}

internal sealed class UpdateServiceWorkValidator : AbstractValidator<UpdateServiceWorkCommand>
{
    public UpdateServiceWorkValidator()
    {
        RuleFor(x => x.Diagnosis).MaximumLength(2000);
        RuleFor(x => x.WorkPerformed).MaximumLength(2000);
        RuleFor(x => x.ServiceCost).GreaterThanOrEqualTo(0).WithMessage("El valor del servicio no puede ser negativo.");
    }
}

internal sealed class UpdateServiceWorkHandler(IAppDbContext db) : IHandler<UpdateServiceWorkCommand, Done>
{
    public async Task<Result<Done>> Handle(UpdateServiceWorkCommand c, CancellationToken ct)
    {
        var order = await ServiceShared.LoadAsync(db, c.OrderId, ct);
        if (order.IsFailure) return order.Error!;
        return await ServiceShared.SaveAsync(db, order.Value.UpdateWork(c.Diagnosis, c.WorkPerformed, order.Value.ServiceCost), ct);
    }
}

internal sealed class AdvanceServiceOrderHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock, Inventory.MaterialsService materials)
    : IHandler<AdvanceServiceOrderCommand, Done>
{
    public async Task<Result<Done>> Handle(AdvanceServiceOrderCommand c, CancellationToken ct)
    {
        var order = await ServiceShared.LoadAsync(db, c.OrderId, ct);
        if (order.IsFailure) return order.Error!;
        var o = order.Value;
        var now = clock.GetUtcNow();
        if (o.IsClosed || c.Revision.HasValue && c.Revision != o.RowVersion)
            return Error.Conflict("order.changed", "La orden cambió. Actualiza la ficha.");
        var actor = user.UserId!.Value;
        if (c.Waiting is { } waiting)
        {
            if (o.Status != ServiceOrderStatus.Repairing) return Error.Conflict("order.stage", "La orden no está en reparación.");
            if (waiting) o.MarkWaitingForParts("Esperando repuesto"); else o.ClearWaitingForParts();
            return await ServiceShared.SaveAsync(db, o.AddNote(waiting ? "Esperando repuesto" : "Reparación reanudada", actor, now), ct);
        }
        if (c.Reject != null)
        {
            if (o.Status != ServiceOrderStatus.PendingApproval || o.QuoteState is not ("Enviado" or "Rechazado") ||
                c.Reject.Trim().Length is not (>= 4 and <= 500) || c.Status != ServiceOrderStatus.ReadyForDelivery)
                return Error.Validation("service.reject", "Revisa el presupuesto y el motivo del rechazo.");
            var before = o.CaptureBoardState();
            if (o.QuoteState == "Enviado") o.DecideBoardQuote(false, now);
            await materials.ReleaseReservationsAsync(o, ct);
            o.SetBoardReport("Presupuesto rechazado. Devolución sin reparación.", 0, null);
            o.MoveOnBoard(ServiceOrderStatus.ReadyForDelivery, before, actor, now);
            return await ServiceShared.SaveAsync(db, o.AddNote("Rechazo · " + c.Reject.Trim(), actor, now), ct);
        }
        if (c.Approve && o.Status == ServiceOrderStatus.PendingApproval && o.QuoteState == "Enviado" && c.Status == ServiceOrderStatus.Repairing)
        {
            o.DecideBoardQuote(true, now);
            o.AddNote("Aprobación presencial registrada.", actor, now);
        }
        if (c.Status == ServiceOrderStatus.ReadyForDelivery && o.Status == ServiceOrderStatus.Repairing)
        {
            if (o.WaitingForParts || o.Checks.All(x => x.Key != "final-test") ||
                o.Parts.Any(p => p.VisitId == null && p.ProductId != null && !p.Confirmed))
                return Error.Conflict("service.test", "Completa los repuestos y la prueba final.");
            if (string.IsNullOrWhiteSpace(o.WorkPerformed)) o.UpdateWork(o.Diagnosis, "Reparación y prueba final completadas.", o.ServiceCost);
        }
        if (o.Status == ServiceOrderStatus.PendingApproval && c.Status == ServiceOrderStatus.Repairing && o.QuoteState != "Aprobado")
            return Error.Conflict("service.approval_required", "El cliente aún no aprobó el presupuesto.");
        var transition = o.Advance(c.Status, user.UserId!.Value, now);
        if (transition.IsFailure) return transition.Error!;
        if (c.Status == ServiceOrderStatus.PendingApproval)
        {
            var sent = o.SendQuote(await ServiceShared.PricingFor(db, o, ct), o.WorkPerformed, now);
            if (sent.IsFailure) return sent.Error!;
            if (c.Approve)
            {
                o.DecideBoardQuote(true, now);
                o.AddNote("Aprobación presencial registrada.", actor, now);
                var repair = o.Advance(ServiceOrderStatus.Repairing, actor, now.AddMilliseconds(1));
                if (repair.IsFailure) return repair.Error!;
            }
        }
        if (o.Status == ServiceOrderStatus.Repairing)
            await materials.ReserveForApprovedQuoteAsync(o, ct);
        return await ServiceShared.SaveAsync(db, transition, ct);
    }
}

internal sealed class AddServiceNoteValidator : AbstractValidator<AddServiceNoteCommand>
{
    public AddServiceNoteValidator()
    {
        RuleFor(x => x.Visibility).IsInEnum();
        RuleFor(x => x.Text).NotEmpty().WithMessage("Escribe la observación.").MaximumLength(2000);
    }
}

internal sealed class AddServiceNoteHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock) : IHandler<AddServiceNoteCommand, Done>
{
    public async Task<Result<Done>> Handle(AddServiceNoteCommand c, CancellationToken ct)
    {
        var order = await ServiceShared.LoadAsync(db, c.OrderId, ct);
        if (order.IsFailure) return order.Error!;
        if (c.Call)
        {
            if (user.IsSupportSession || !user.HasPermission(Module.Service, PermissionAction.Edit) &&
                !user.HasPermission(Module.Service, PermissionAction.Deliver))
                return Error.Forbidden("call.denied", "No puedes registrar llamadas.");
            if (c.Text is not ("Contestó" or "No contestó" or "Aprobó" or "Rechazó"))
                return Error.Validation("call.outcome", "Elige el resultado de la llamada.");
            order.Value.RecordContact(c.Text, "Llamada", clock.GetUtcNow(), user.UserId!.Value);
            await db.SaveChangesAsync(ct);
            return new Done();
        }
        return await ServiceShared.SaveAsync(db, order.Value.AddNote(c.Text, user.UserId!.Value, clock.GetUtcNow(), c.Visibility == NoteVisibility.VisibleAlCliente), ct);
    }
}

/// <summary>Registra un repuesto en la orden y lo descuenta del inventario (salida «Repuesto para servicio técnico»).</summary>
internal sealed class AddServicePartHandler(IAppDbContext db, Inventory.InventoryAccess access, Inventory.MaterialsService materials, TimeProvider clock)
    : IHandler<AddServicePartCommand, Done>
{
    public async Task<Result<Done>> Handle(AddServicePartCommand c, CancellationToken ct)
    {
        var loaded = await ServiceShared.LoadAsync(db, c.OrderId, ct);
        if (loaded.IsFailure) return loaded.Error!;
        var o = loaded.Value;
        if (o.IsClosed || (!c.Step.HasValue && !access.CanPrice(o)) || !access.CanUseMaterials || !access.CanUseAnyOrder && o.TechnicianUserId != access.UserId)
            return Error.Forbidden("order.lines", "No puedes modificar esta orden.");
        var before = o.CaptureBoardState();
        if (c.Step.HasValue)
        {
            if (o.Status != ServiceOrderStatus.Repairing) return Error.Conflict("order.stage", "La orden debe estar en reparación.");
            var consumed = await materials.ConsumeParts(o, c.Step, ct);
            if (consumed.IsFailure) return consumed.Error!;
        }
        else if (c.Remove.HasValue)
        {
            var line = o.Parts.SingleOrDefault(p => p.Id == c.Remove && !p.Confirmed && p.VisitId == null);
            if (line is null) return Error.Conflict("order.line", "No se puede quitar esta línea.");
            o.RemoveBudgetLine(line);
            db.OrderMaterials.Remove(line);
        }
        else
        {
            var product = c.ProductId.HasValue ? await db.Products.FirstOrDefaultAsync(p => p.Id == c.ProductId, ct) : null;
            var name = string.IsNullOrWhiteSpace(c.Description) ? product?.Name : c.Description.Trim();
            var price = product is { IsBillable: false } ? 0 : c.UnitPrice ?? product?.CashPrice ?? 0;
            if (name?.Length is not (>= 1 and <= 240) || c.Quantity is <= 0 or > 999999 || price is < 0 or > 999999 ||
                c.ProductId.HasValue && (product is null || !product.IsActive || product.Kind == ItemKind.Tool || c.Labor) || decimal.Round(c.Quantity, 3) != c.Quantity ||
                product is { AllowsDecimals: false } && decimal.Truncate(c.Quantity) != c.Quantity)
                return Error.Validation("order.line", "Revisa el producto, la descripción, la cantidad y el precio.");
            o.AddBudgetLine(OrderMaterial.BudgetLine(o.CompanyId, o.Id, c.Labor, name, c.Quantity, price, c.ProductId));
        }
        if (!c.Step.HasValue)
        {
            var rate = await ServiceShared.PricingFor(db, o, ct);
            o.RefreshDraft(rate);
            if (o.QuoteState != null || o.Status == ServiceOrderStatus.PendingApproval)
            {
                var now = clock.GetUtcNow();
                var sent = o.SendQuote(rate, o.QuoteDetail ?? "", now);
                if (sent.IsFailure) return sent.Error!;
                await materials.ReleaseReservationsAsync(o, ct);
                if (o.Status != ServiceOrderStatus.PendingApproval)
                    o.MoveOnBoard(ServiceOrderStatus.PendingApproval, before, access.UserId!.Value, now);
            }
        }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Error.Conflict("order.changed", "La orden cambió. Actualiza la pantalla."); }
        return new Done();
    }
}

internal sealed class AddServiceAttachmentValidator : AbstractValidator<AddServiceAttachmentCommand>
{
    public AddServiceAttachmentValidator() =>
        RuleFor(x => x.FileName).NotEmpty().WithMessage("Selecciona un archivo.").MaximumLength(200);
}

internal sealed class AddServiceAttachmentHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock)
    : IHandler<AddServiceAttachmentCommand, Done>
{
    public async Task<Result<Done>> Handle(AddServiceAttachmentCommand c, CancellationToken ct)
    {
        var order = await ServiceShared.LoadAsync(db, c.OrderId, ct);
        if (order.IsFailure) return order.Error!;
        // La carga real a Google Drive llega con su integración; por ahora se registra el nombre del archivo.
        return await ServiceShared.SaveAsync(db, order.Value.AddAttachment(c.FileName, null, user.UserId!.Value, clock.GetUtcNow()), ct);
    }
}

internal sealed class SetServiceCheckHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock) : IHandler<SetServiceCheckCommand, Done>
{
    public async Task<Result<Done>> Handle(SetServiceCheckCommand c, CancellationToken ct)
    {
        var order = await ServiceShared.LoadAsync(db, c.OrderId, ct);
        if (order.IsFailure) return order.Error!;
        var repair = order.Value.Status == ServiceOrderStatus.Repairing && (c.Key == "final-test" ||
            order.Value.Parts.Any(p => p.ProductId == null && c.Key == p.Id.ToString("N")));
        if (!repair && !await db.DeliveryRequirements.AnyAsync(r => r.Key == c.Key, ct))
            return Error.NotFound("service.requirement_not_found", "Ese requisito de entrega no existe.");
        return await ServiceShared.SaveAsync(db, order.Value.SetCheck(c.Key, c.Done, user.UserId!.Value, clock.GetUtcNow()), ct);
    }
}

internal sealed class DeliverServiceOrderValidator : AbstractValidator<DeliverServiceOrderCommand>
{
    public DeliverServiceOrderValidator()
    {
        RuleFor(x => x.ReceiverName).MaximumLength(120);
        RuleFor(x => x.ReceiverIdNumber).NotEmpty().WithMessage("Ingresa la cédula de quien retira.")
            .Matches("^[0-9]{10}$").WithMessage("La cédula debe tener 10 dígitos.");
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

internal sealed class DeliverServiceOrderHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock, Inventory.MaterialsService materials)
    : IHandler<DeliverServiceOrderCommand, Done>
{
    public async Task<Result<Done>> Handle(DeliverServiceOrderCommand c, CancellationToken ct)
    {
        var order = await ServiceShared.LoadAsync(db, c.OrderId, ct);
        if (order.IsFailure) return order.Error!;
        if (!user.HasPermission(Module.Service, PermissionAction.Deliver))
            return Error.Forbidden("order.delivery", "Solo caja o administración puede entregar.");
        var requirements = await db.DeliveryRequirements.ToListAsync(ct);
        var validKeys = c.CheckedKeys.Where(k => requirements.Any(r => r.Key == k)).ToList();
        var now = clock.GetUtcNow();
        var o = order.Value;
        var prefs = (await db.Companies.SingleAsync(x => x.Id == o.CompanyId, ct)).ReadTechnicalPreferences();
        var amount = o.CalculateQuote(o.QuotePolicy(prefs.PricePolicy())).Balance;
        if (c.Payment == DeliveryPayment.PaidAtCashier && (c.Amount != amount || !prefs.EffectivePaymentMethods().Contains(c.Method ?? "")))
            return Error.Validation("service.payment", "El monto debe cubrir el saldo y el método debe estar habilitado.");
        if (c.Signature is not { Length: > 16 and <= 200000 } || !c.Signature.AsSpan(0, 8).SequenceEqual(new byte[] { 137,80,78,71,13,10,26,10 }))
            return Error.Validation("service.signature", "Registra la firma de quien retira.");
        var recipient = string.IsNullOrWhiteSpace(c.ReceiverName)
            ? await db.Customers.Where(x => x.Id == o.CustomerId).Select(x => x.Name).SingleAsync(ct)
            : c.ReceiverName.Trim();
        var delivery = order.Value.Deliver(requirements, validKeys, recipient, c.ReceiverIdNumber,
            c.Payment, c.Note, user.UserId!.Value, now);
        if (delivery.IsFailure) return delivery.Error!;
        o.RegisterDelivery(c.Payment == DeliveryPayment.PaidAtCashier ? c.Method : null,
            c.Payment == DeliveryPayment.PaidAtCashier ? amount : 0, c.Signature, DateOnly.FromDateTime(now.UtcDateTime.AddHours(-5)),
            o.QuoteState == "Rechazado" ? 0 : prefs.WarrantyDays);
        if (o.QuoteState != "Rechazado")
        {
            var stock = await materials.ConsumeParts(o, null, ct);
            if (stock.IsFailure) return stock.Error!;
        }
        var secrets = await db.ServiceEquipmentSecrets.Where(secret => secret.OrderId == c.OrderId && secret.ErasedAt == null).ToListAsync(ct);
        foreach (var secret in secrets) secret.Erase(now);
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

public sealed record ScheduleOrder(uint Revision, Guid? Technician, DateOnly? Promise, IntakePriority? Priority, string? Cancel)
{
    public Guid OrderId { get; init; }
}

internal sealed class ScheduleOrderHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock, Inventory.MaterialsService materials)
    : IHandler<ScheduleOrder, Done>
{
    public async Task<Result<Done>> Handle(ScheduleOrder request, CancellationToken ct)
    {
        var loaded = await ServiceShared.LoadAsync(db, request.OrderId, ct);
        if (loaded.IsFailure) return loaded.Error!;
        var order = loaded.Value;
        if (order.IsClosed || order.RowVersion != request.Revision)
            return Error.Conflict("order.version", "La orden cambió o ya está cerrada. Actualiza la ficha.");
        if (user.UserId is not { } actor || user.IsSupportSession) return Guard.NoCompany;
        var now = clock.GetUtcNow();
        if (request.Cancel != null)
        {
            if (user.Role is not (CompanyRole.CompanyOwner or CompanyRole.CompanyAdmin or CompanyRole.Supervisor))
                return Error.Forbidden("service.cancel", "No puedes cancelar órdenes.");
            if (request.Cancel.Trim().Length is not (>= 4 and <= 500))
                return Error.Validation("service.reason", "Indica el motivo de cancelación.");
            await materials.ReleaseReservationsAsync(order, ct);
            order.Cancel(request.Cancel.Trim(), actor, now);
        }
        else
        {
            if (request.Technician is { } id && !await db.Memberships.AnyAsync(m => m.UserId == id &&
                m.Status == MembershipStatus.Active && (m.Role == CompanyRole.Technician || m.Role == CompanyRole.Supervisor), ct))
                return Error.Validation("service.technician", "Selecciona un técnico activo.");
            if (request.Priority is { } priority && !Enum.IsDefined(priority))
                return Error.Validation("service.priority", "Prioridad desconocida.");
            var intake = await db.ServiceIntakes.SingleOrDefaultAsync(i => i.OrderId == order.Id, ct);
            if (DateRules.Check(DateField.Promise, request.Promise, clock, intake?.EstimatedDelivery ?? order.LegacyPromise) is { } dateError) return dateError;
            order.Schedule(intake, request.Technician, request.Promise, request.Priority);
            order.AddNote(request.Priority != null ? $"Prioridad · {request.Priority}" :
                request.Promise != null ? $"Fecha prometida · {request.Promise:dd/MM/yyyy}" : "Técnico reasignado", actor, now);
        }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Error.Conflict("service.changed", "Actualiza la ficha."); }
        return new Done();
    }
}
