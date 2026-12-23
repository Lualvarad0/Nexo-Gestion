using Nexo.Domain.Common;

namespace Nexo.Domain.Service;

/// <summary>Flujo de servicio técnico del prototipo. El primero y el último estado son fijos.</summary>
public enum ServiceOrderStatus
{
    Received,
    Diagnosing,
    PendingApproval,
    Repairing,
    ReadyForDelivery,
    Delivered,
}

public enum DeliveryPayment { PaidAtCashier, SupervisorAuthorized, Warranty }

/// <summary>Orden de trabajo de un equipo recibido. Las notas son cronológicas y no se pueden borrar.</summary>
public sealed partial class ServiceOrder : TenantEntity
{
    private readonly List<ServiceOrderNote> _notes = [];
    private readonly List<ServiceOrderStatusChange> _statusChanges = [];
    private readonly List<Nexo.Domain.Inventory.OrderMaterial> _parts = [];
    private readonly List<ServiceOrderAttachment> _attachments = [];
    private readonly List<ServiceOrderCheck> _checks = [];

    private ServiceOrder() { }

    public int Number { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid? BranchId { get; private set; }
    public string DeviceType { get; private set; } = "";
    public string Brand { get; private set; } = "";
    public string Model { get; private set; } = "";
    public string SerialNumber { get; private set; } = "";
    public string Accessories { get; private set; } = "";
    public string Condition { get; private set; } = "";
    public string ReportedIssue { get; private set; } = "";
    public DateTimeOffset ReceivedAt { get; private set; }
    public Guid ReceivedByUserId { get; private set; }
    public Guid TechnicianUserId { get; private set; }
    public ServiceOrderStatus Status { get; private set; } = ServiceOrderStatus.Received;
    public string Diagnosis { get; private set; } = "";
    public string WorkPerformed { get; private set; } = "";
    public decimal ServiceCost { get; private set; }
    public DateOnly? WarrantyUntil { get; private set; }
    public DateTimeOffset StateSince { get; private set; }
    public DateTimeOffset? ReadyAt { get; private set; }
    public DateTimeOffset? DeliveredAt { get; private set; }
    public Guid? DeliveredByUserId { get; private set; }
    public string? ReceiverName { get; private set; }
    public string? ReceiverIdNumber { get; private set; }
    public DeliveryPayment? Payment { get; private set; }
    public string? DeliveryNote { get; private set; }

    // Datos de la recepción que van en el comprobante impreso.
    public decimal? ReviewFee { get; private set; }
    public decimal? EstimatedCost { get; private set; }
    public decimal AdvancePaid { get; private set; }
    public string? AdvanceMethod { get; private set; }
    public string? Observations { get; private set; }

    /// <summary>Valor del servicio: el registrado por el técnico o, si aún no existe, el estimado al recibir.</summary>
    public decimal ServiceValue => QuoteState == "Rechazado" || ServiceCost > 0 ? ServiceCost : EstimatedCost ?? 0;

    /// <summary>Saldo: servicio + materiales cobrados confirmados − abonos.</summary>
    public decimal Balance => IsClosed && Payment == DeliveryPayment.PaidAtCashier ? 0 : Math.Max(0, ServiceValue + MaterialsCharged - AdvancePaid);

    public IReadOnlyList<ServiceOrderNote> Notes => _notes;
    public IReadOnlyList<ServiceOrderStatusChange> StatusChanges => _statusChanges;
    public IReadOnlyList<Nexo.Domain.Inventory.OrderMaterial> Parts => _parts;
    public IReadOnlyList<ServiceOrderAttachment> Attachments => _attachments;
    public IReadOnlyList<ServiceOrderCheck> Checks => _checks;

    public string? Prefix { get; private set; }
    public void SetPrefix(string prefix) => Prefix = prefix;
    public string Code => FormatCode(Number, Prefix);
    public static string FormatCode(int number, string? prefix) => $"{prefix ?? "ST-"}{number:D4}";

    public static string FormatCode(int number) => $"ST-{number:D4}";

    public static ServiceOrder Receive(Guid companyId, int number, Guid customerId, Guid? branchId, string deviceType,
        string brand, string model, string serialNumber, string accessories, string condition, string reportedIssue,
        Guid receivedBy, Guid technician, DateTimeOffset now)
    {
        var order = new ServiceOrder
        {
            Number = number,
            CustomerId = customerId,
            BranchId = branchId,
            DeviceType = deviceType.Trim(),
            Brand = brand.Trim(),
            Model = model.Trim(),
            SerialNumber = serialNumber.Trim(),
            Accessories = string.IsNullOrWhiteSpace(accessories) ? "Ninguno" : accessories.Trim(),
            Condition = condition.Trim(),
            ReportedIssue = reportedIssue.Trim(),
            ReceivedAt = now,
            StateSince = now,
            ReceivedByUserId = receivedBy,
            TechnicianUserId = technician,
        };
        order.AssignCompany(companyId);
        order._statusChanges.Add(new ServiceOrderStatusChange(companyId, ServiceOrderStatus.Received, now, receivedBy));
        order._notes.Add(new ServiceOrderNote(companyId, "Equipo recibido en mostrador.", now, receivedBy));
        return order;
    }

    /// <summary>Valor estimado, abono (o pago total) y observaciones que se acuerdan con el cliente al recibir el equipo.</summary>
    public Result SetReceptionTerms(decimal? estimatedCost, decimal advancePaid, string? advanceMethod, string? observations)
    {
        if (estimatedCost is < 0) return Error.Validation("service.estimate_invalid", "El valor estimado no puede ser negativo.");
        if (advancePaid < 0) return Error.Validation("service.advance_invalid", "El abono no puede ser negativo.");
        if (estimatedCost is { } estimate && advancePaid > estimate)
            return Error.Validation("service.advance_exceeds", "El abono no puede superar el valor estimado.");
        EstimatedCost = estimatedCost;
        AdvancePaid = Math.Round(advancePaid, 2);
        AdvanceMethod = advancePaid > 0 ? (string.IsNullOrWhiteSpace(advanceMethod) ? "Efectivo" : advanceMethod.Trim()) : null;
        Observations = string.IsNullOrWhiteSpace(observations) ? null : observations.Trim();
        return Result.Success();
    }

    public void SetReviewFee(decimal? fee) => ReviewFee = fee;

    public DateOnly? LegacyPromise { get; private set; }
    public IntakePriority LegacyPriority { get; private set; }
    public string? CancellationReason { get; private set; }
    public bool IsClosed => Status == ServiceOrderStatus.Delivered || CancellationReason != null;

    public void Schedule(ServiceIntake? intake, Guid? technician, DateOnly? promise, IntakePriority? priority)
    {
        TechnicianUserId = technician ?? TechnicianUserId;
        if (intake != null) intake.Schedule(promise, priority);
        else
        {
            LegacyPromise = promise ?? LegacyPromise;
            LegacyPriority = priority ?? LegacyPriority;
        }
    }

    public void Cancel(string reason, Guid actor, DateTimeOffset now)
    {
        AddNote("Orden cancelada · " + reason, actor, now);
        CancellationReason = reason;
        QuoteToken = null;
    }

    /// <summary>Siguiente estado del flujo, o null si la orden está lista para entregar o cerrada.</summary>
    public ServiceOrderStatus? NextStatus => Status switch
    {
        ServiceOrderStatus.Received => ServiceOrderStatus.Diagnosing,
        ServiceOrderStatus.Diagnosing => ServiceOrderStatus.PendingApproval,
        ServiceOrderStatus.PendingApproval => ServiceOrderStatus.Repairing,
        ServiceOrderStatus.Repairing => ServiceOrderStatus.ReadyForDelivery,
        _ => null,
    };

    public Result UpdateWork(string diagnosis, string workPerformed, decimal serviceCost)
    {
        if (IsClosed) return Closed();
        if (serviceCost < 0) return Error.Validation("service.cost_invalid", "El valor del servicio no puede ser negativo.");
        Diagnosis = diagnosis.Trim();
        WorkPerformed = workPerformed.Trim();
        ServiceCost = serviceCost;
        return Result.Success();
    }

    public Result Advance(ServiceOrderStatus target, Guid by, DateTimeOffset now)
    {
        if (IsClosed) return Closed();
        if (target == ServiceOrderStatus.Delivered)
            return Error.Validation("service.use_delivery", "Para cerrar la orden usa «Marcar como entregado».");
        if (NextStatus != target)
            return Error.Conflict("service.invalid_transition", "Ese cambio de estado no sigue el flujo de servicio técnico.");
        if (target == ServiceOrderStatus.PendingApproval && string.IsNullOrWhiteSpace(Diagnosis))
            return Error.Validation("service.diagnosis_required", "Escribe el diagnóstico antes de enviarlo a aprobación.");
        if (target == ServiceOrderStatus.ReadyForDelivery && string.IsNullOrWhiteSpace(WorkPerformed))
            return Error.Validation("service.work_required", "Registra el trabajo realizado.");

        Status = target;
        StateSince = now;
        _statusChanges.Add(new ServiceOrderStatusChange(CompanyId, target, now, by));
        if (target == ServiceOrderStatus.ReadyForDelivery)
        {
            ReadyAt = now;
            SetCheck(DeliveryRequirement.RepairCompletedKey, true, by, now);
        }
        return Result.Success();
    }

    public void RecordContact(string text, string channel, DateTimeOffset now, Guid actor = default, string? externalId = null)
        => _notes.Add(new ServiceOrderNote(CompanyId, text, now, actor, false, channel) { ExternalId = externalId });

    public Result AddNote(string text, Guid by, DateTimeOffset now, bool visible = false, string? channel = null)
    {
        if (IsClosed) return Closed();
        if (string.IsNullOrWhiteSpace(text)) return Error.Validation("service.note_required", "Escribe la observación.");
        _notes.Add(new ServiceOrderNote(CompanyId, text.Trim(), now, by, visible, channel));
        return Result.Success();
    }

    public Result AddPart(Guid productId, int quantity, Guid by, DateTimeOffset now)
    {
        if (IsClosed) return Closed();
        if (quantity <= 0) return Error.Validation("service.part_quantity_invalid", "La cantidad debe ser mayor que cero.");
        var existing = _parts.FirstOrDefault(p => p.ProductId == productId);
        if (existing is null) _parts.Add(Nexo.Domain.Inventory.OrderMaterial.Historical(CompanyId, Id, productId, quantity, by, now));
        else existing.Increase(quantity);
        return Result.Success();
    }

    public Result AddAttachment(string fileName, string? storageReference, Guid by, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return Error.Validation("service.file_required", "Selecciona un archivo.");
        _attachments.Add(new ServiceOrderAttachment(CompanyId, fileName.Trim(), storageReference, now, by));
        return Result.Success();
    }

    public Result SetCheck(string key, bool done, Guid by, DateTimeOffset now)
    {
        if (IsClosed) return Closed();
        var check = _checks.FirstOrDefault(c => c.Key == key);
        if (done && check is null) _checks.Add(new ServiceOrderCheck(CompanyId, key, now, by));
        if (!done && check is not null) _checks.Remove(check);
        return Result.Success();
    }

    /// <summary>Cierra la orden. Exige todos los requisitos de entrega definidos por la empresa y los datos de quien retira.</summary>
    public Result Deliver(IReadOnlyCollection<DeliveryRequirement> requirements, IReadOnlyCollection<string> checkedKeys,
        string receiverName, string receiverIdNumber, DeliveryPayment payment, string? note, Guid by, DateTimeOffset now)
    {
        if (IsClosed) return Closed();
        if (Status != ServiceOrderStatus.ReadyForDelivery)
            return Error.Conflict("service.not_ready", "La orden debe estar lista para entregar.");
        foreach (var key in checkedKeys) SetCheck(key, true, by, now);
        var missing = requirements.Where(r => _checks.All(c => c.Key != r.Key)).Select(r => r.Title).ToList();
        if (missing.Count > 0)
            return Error.Validation("service.requirements_missing", $"Falta: {string.Join(", ", missing)}.");
        if (string.IsNullOrWhiteSpace(receiverName) || string.IsNullOrWhiteSpace(receiverIdNumber))
            return Error.Validation("service.receiver_required", "Ingresa nombre y cédula de quien retira.");

        Status = ServiceOrderStatus.Delivered;
        StateSince = now;
        DeliveredAt = now;
        DeliveredByUserId = by;
        ReceiverName = receiverName.Trim();
        ReceiverIdNumber = receiverIdNumber.Trim();
        Payment = payment;
        DeliveryNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        _statusChanges.Add(new ServiceOrderStatusChange(CompanyId, ServiceOrderStatus.Delivered, now, by));
        _notes.Add(new ServiceOrderNote(CompanyId, $"Entregado a {ReceiverName} (CI {ReceiverIdNumber}).", now, by));
        return Result.Success();
    }

    private static Error Closed() => Error.Conflict("service.closed", "La orden ya fue entregada y no se puede modificar.");
}

public sealed class ServiceOrderNote : Entity, ITenantEntity
{
    public string? ExternalId { get; init; }
    private ServiceOrderNote() { }

    public bool VisibleToCustomer { get; private set; }
    public string? Channel { get; private set; }

    internal ServiceOrderNote(Guid companyId, string text, DateTimeOffset at, Guid by, bool visible = false, string? channel = null)
    {
        VisibleToCustomer = visible;
        Channel = channel;
        CompanyId = companyId;
        Text = text;
        At = at;
        ByUserId = by;
    }

    public Guid CompanyId { get; private set; }
    public string Text { get; private set; } = "";
    public DateTimeOffset At { get; private set; }
    public Guid ByUserId { get; private set; }
}

public sealed partial class ServiceOrderStatusChange : Entity, ITenantEntity
{
    private ServiceOrderStatusChange() { }

    internal ServiceOrderStatusChange(Guid companyId, ServiceOrderStatus status, DateTimeOffset at, Guid by)
    {
        CompanyId = companyId;
        Status = status;
        At = at;
        ByUserId = by;
    }

    public Guid CompanyId { get; private set; }
    public ServiceOrderStatus Status { get; private set; }
    public DateTimeOffset At { get; private set; }
    public Guid ByUserId { get; private set; }
}

public sealed class ServiceOrderAttachment : Entity, ITenantEntity
{
    private ServiceOrderAttachment() { }

    internal ServiceOrderAttachment(Guid companyId, string fileName, string? storageReference, DateTimeOffset at, Guid by)
    {
        CompanyId = companyId;
        FileName = fileName;
        StorageReference = storageReference;
        At = at;
        ByUserId = by;
    }

    public Guid CompanyId { get; private set; }
    public string FileName { get; private set; } = "";
    public string? StorageReference { get; private set; }
    public DateTimeOffset At { get; private set; }
    public Guid ByUserId { get; private set; }
}

public sealed class ServiceOrderCheck : Entity, ITenantEntity
{
    private ServiceOrderCheck() { }

    internal ServiceOrderCheck(Guid companyId, string key, DateTimeOffset at, Guid by)
    {
        CompanyId = companyId;
        Key = key;
        At = at;
        ByUserId = by;
    }

    public Guid CompanyId { get; private set; }
    public string Key { get; private set; } = "";
    public DateTimeOffset At { get; private set; }
    public Guid ByUserId { get; private set; }
}

/// <summary>Requisito para marcar un equipo como entregado, definido por cada empresa en Configuración.</summary>
public sealed class DeliveryRequirement : TenantEntity
{
    public const string RepairCompletedKey = "repair-completed";

    private DeliveryRequirement() { }

    public string Key { get; private set; } = "";
    public string Title { get; private set; } = "";
    public string Description { get; private set; } = "";
    public int SortOrder { get; private set; }

    public static DeliveryRequirement Create(string key, string title, string description, int sortOrder) => new()
    {
        Key = key,
        Title = title,
        Description = description,
        SortOrder = sortOrder,
    };
}
