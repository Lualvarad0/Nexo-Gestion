using System.Text.Json;

namespace Nexo.Domain.Service;

public sealed record ServiceBoardSnapshot(ServiceOrderStatus Status, DateTimeOffset StateSince, decimal ServiceCost,
    DateOnly? WarrantyUntil, string WorkPerformed, DateTimeOffset? ReadyAt, DateTimeOffset? DeliveredAt,
    Guid? DeliveredBy, string? Receiver, string? ReceiverId, DeliveryPayment? Payment, string? PaymentMethod,
    string? QuoteState, string? QuoteDetail, DateTimeOffset? QuoteSentAt, DateTimeOffset? QuoteAnsweredAt, int? WarrantyDays);

public sealed partial class ServiceOrder
{
    public DateTimeOffset? QuoteOpenedAt { get; private set; }
    public byte[]? DeliverySignature { get; private set; }
    public decimal? ReceivedAmount { get; private set; }

    public void RegisterOpening(DateTimeOffset at) => QuoteOpenedAt ??= at;
    public void RegisterDelivery(string? method, decimal amount, byte[]? signature, DateOnly day, int warrantyDays)
    {
        BoardPaymentMethod = method;
        ReceivedAmount = amount;
        DeliverySignature = signature;
        BoardWarrantyDays = warrantyDays;
        WarrantyUntil = warrantyDays > 0 ? day.AddDays(warrantyDays) : null;
    }

    public uint RowVersion { get; private set; }
    public string? QuoteState { get; private set; }
    public string? QuoteDetail { get; private set; }
    public DateTimeOffset? QuoteSentAt { get; private set; }
    public DateTimeOffset? QuoteAnsweredAt { get; private set; }
    public int? BoardWarrantyDays { get; private set; }
    public string? BoardPaymentMethod { get; private set; }

    public ServiceBoardSnapshot CaptureBoardState() => new(Status, StateSince, ServiceCost, WarrantyUntil, WorkPerformed,
        ReadyAt, DeliveredAt, DeliveredByUserId, ReceiverName, ReceiverIdNumber, Payment, BoardPaymentMethod,
        QuoteState, QuoteDetail, QuoteSentAt, QuoteAnsweredAt, BoardWarrantyDays);

    public void SetBoardQuote(decimal amount, string detail, DateTimeOffset now)
    {
        ServiceCost = amount;
        QuoteDetail = detail;
        QuoteState = "Enviado";
        QuoteSentAt = now;
        QuoteOpenedAt = null;
        QuoteAnsweredAt = null;
    }

    public void DecideBoardQuote(bool approved, DateTimeOffset now)
    {
        QuoteState = approved ? "Aprobado" : "Rechazado";
        QuoteAnsweredAt = now;
        if (!approved)
        {
            ServiceCost = CalculateQuote(QuotePolicy(Nexo.Domain.Platform.Pricing.Default)).Total;
            MaterialsCharged = 0;
        }
        var history = Versions();
        if (history.Length > 0)
        {
            history[^1] = history[^1] with { State = QuoteState, AnsweredAt = now };
            QuoteHistoryJson = JsonSerializer.Serialize(history);
        }
    }

    public void SetBoardReport(string work, int days, DateOnly? warranty)
    {
        WorkPerformed = work;
        BoardWarrantyDays = days;
        WarrantyUntil = warranty;
    }

    public void SetBoardDelivery(string name, string document, string? payment, DateTimeOffset at, Guid who)
    {
        ReceiverName = name;
        ReceiverIdNumber = document;
        BoardPaymentMethod = payment;
        Payment = payment is null ? null : DeliveryPayment.PaidAtCashier;
        DeliveredAt = at;
        DeliveredByUserId = who;
    }

    public ServiceOrderStatusChange MoveOnBoard(ServiceOrderStatus target, ServiceBoardSnapshot before, Guid by, DateTimeOffset now)
    {
        Status = target;
        StateSince = now;
        if (target == ServiceOrderStatus.ReadyForDelivery) ReadyAt = now;
        var change = new ServiceOrderStatusChange(CompanyId, target, now, by);
        change.SetBoardContext(before);
        _statusChanges.Add(change);
        return change;
    }

    public void UndoBoardMove(ServiceOrderStatusChange change, Guid actor, DateTimeOffset now)
    {
        var before = JsonSerializer.Deserialize<ServiceBoardSnapshot>(change.BoardBefore!)!;
        var from = Status;
        Status = before.Status;
        StateSince = now;
        ServiceCost = before.ServiceCost;
        WarrantyUntil = before.WarrantyUntil;
        WorkPerformed = before.WorkPerformed;
        ReadyAt = before.ReadyAt;
        DeliveredAt = before.DeliveredAt;
        DeliveredByUserId = before.DeliveredBy;
        ReceiverName = before.Receiver;
        ReceiverIdNumber = before.ReceiverId;
        Payment = before.Payment;
        BoardPaymentMethod = before.PaymentMethod;
        QuoteState = before.QuoteState;
        QuoteDetail = before.QuoteDetail;
        QuoteSentAt = before.QuoteSentAt;
        QuoteAnsweredAt = before.QuoteAnsweredAt;
        BoardWarrantyDays = before.WarrantyDays;
        var reversal = new ServiceOrderStatusChange(CompanyId, Status, now, actor);
        reversal.SetReversal(from, change.Id);
        _statusChanges.Add(reversal);
    }
}

public sealed partial class ServiceOrderStatusChange
{
    public ServiceOrderStatus? PreviousStatus { get; private set; }
    public string? BoardBefore { get; private set; }
    public Guid? RevertsEventId { get; private set; }

    internal void SetBoardContext(ServiceBoardSnapshot before)
    {
        PreviousStatus = before.Status;
        BoardBefore = JsonSerializer.Serialize(before);
    }

    internal void SetReversal(ServiceOrderStatus from, Guid eventId)
    {
        PreviousStatus = from;
        RevertsEventId = eventId;
    }
}
