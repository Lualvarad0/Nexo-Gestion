using System.Text.RegularExpressions;
using Nexo.Domain.Common;

namespace Nexo.Domain.Sales;

public enum SaleDelivery { Delivered, PendingPickup }

/// <summary>
/// Venta facturada. El stock se descuenta de la ubicación de venta al registrarla; el cobro puede quedar con saldo
/// (abonos) y la entrega puede quedar pendiente de retiro, con recordatorios hasta que se registre.
/// </summary>
public sealed partial class Sale : TenantEntity
{
    /// <summary>Plazo para cobrar el saldo cuando la forma de pago no indica días de crédito.</summary>
    public const int DefaultTermDays = 30;

    private readonly List<SaleLine> _lines = [];
    private readonly List<SalePayment> _payments = [];
    private readonly List<SaleNotice> _notices = [];

    private Sale() { }

    public string Establishment { get; private set; } = "001";
    public string EmissionPoint { get; private set; } = "001";
    public int Sequence { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid LocationId { get; private set; }
    public string PaymentMethod { get; private set; } = "";
    public bool CardPricing { get; private set; }
    public DateTimeOffset SoldAt { get; private set; }
    public Guid SoldByUserId { get; private set; }
    public DateOnly DueOn { get; private set; }
    public Guid? CustomerOrderId { get; private set; }
    public SaleDelivery Delivery { get; private set; }
    public DateOnly? PickupOn { get; private set; }
    public DateTimeOffset? DeliveredAt { get; private set; }
    public string? ReceivedBy { get; private set; }
    public string? ReceivedById { get; private set; }
    public Guid? DeliveredByUserId { get; private set; }
    public string? CustomerResponse { get; private set; }
    public IReadOnlyList<SaleLine> Lines => _lines;
    public IReadOnlyList<SalePayment> Payments => _payments;
    public IReadOnlyList<SaleNotice> Notices => _notices;

    public string Invoice => $"{Establishment}-{EmissionPoint}-{Sequence:D9}";
    public decimal? InvoiceTotal { get; private set; }
    public decimal? InvoiceTax { get; private set; }
    public decimal? InvoiceRate { get; private set; }
    public decimal Total => InvoiceTotal ?? _lines.Sum(l => l.Subtotal);
    public void ApplyPricing(Nexo.Domain.Platform.Pricing policy)
    {
        var amounts = policy.Calculate(_lines.Sum(l => l.Subtotal));
        InvoiceTotal = amounts.Total;
        InvoiceTax = amounts.Tax;
        InvoiceRate = policy.Rate;
    }
    public decimal Paid => _payments.Sum(p => p.Amount);
    public decimal Balance => Math.Max(0, Total - Paid);
    public bool IsOverdue(DateOnly today) => Balance > 0 && DueOn < today;

    /// <summary>Días de crédito según el nombre de la forma de pago («Crédito 30 días» → 30).</summary>
    public static int? CreditDays(string paymentMethod)
    {
        var match = CreditPattern().Match(paymentMethod);
        return match.Success ? int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : null;
    }

    public static bool IsCardPayment(string paymentMethod) => paymentMethod.StartsWith("Tarjeta", StringComparison.OrdinalIgnoreCase);

    public static Result<Sale> Create(Guid companyId, string establishment, string emissionPoint, int sequence, Guid customerId, Guid locationId,
        string paymentMethod, DateTimeOffset soldAt, DateOnly soldOn, Guid soldBy, Guid? customerOrderId,
        IEnumerable<(Guid ProductId, int Quantity, decimal UnitPrice, IReadOnlyCollection<string> Serials)> lines)
    {
        if (string.IsNullOrWhiteSpace(paymentMethod)) return Error.Validation("sale.payment_method", "Elige la forma de pago.");
        var sale = new Sale
        {
            Establishment = establishment,
            EmissionPoint = emissionPoint,
            Sequence = sequence,
            CustomerId = customerId,
            LocationId = locationId,
            PaymentMethod = paymentMethod.Trim(),
            CardPricing = IsCardPayment(paymentMethod),
            SoldAt = soldAt,
            SoldByUserId = soldBy,
            DueOn = soldOn.AddDays(CreditDays(paymentMethod) ?? DefaultTermDays),
            CustomerOrderId = customerOrderId,
            Delivery = SaleDelivery.Delivered,
            DeliveredAt = soldAt,
            DeliveredByUserId = soldBy,
        };
        sale.AssignCompany(companyId);
        foreach (var (productId, quantity, price, serials) in lines)
        {
            if (quantity <= 0) return Error.Validation("sale.quantity_invalid", "La cantidad debe ser mayor que cero.");
            if (price < 0) return Error.Validation("sale.price_invalid", "El precio no puede ser negativo.");
            if (sale._lines.Any(l => l.ProductId == productId)) return Error.Validation("sale.duplicated_product", "Un producto aparece dos veces.");
            sale._lines.Add(new SaleLine(companyId, productId, quantity, price, [.. serials]));
        }
        if (sale._lines.Count == 0) return Error.Validation("sale.empty", "Agrega al menos un producto.");
        return sale;
    }

    /// <summary>El cliente retirará después: queda pendiente con recordatorios.</summary>
    public void LeavePendingPickup(DateOnly? pickupOn)
    {
        Delivery = SaleDelivery.PendingPickup;
        PickupOn = pickupOn;
        DeliveredAt = null;
        DeliveredByUserId = null;
    }

    public Result AddPayment(decimal amount, string method, DateTimeOffset at, Guid by)
    {
        if (amount <= 0) return Error.Validation("sale.payment_invalid", "El pago debe ser mayor que cero.");
        if (amount > Balance + 0.005m) return Error.Validation("sale.payment_exceeds", $"El pago supera el saldo pendiente ({Balance:0.00}).");
        var full = amount >= Balance - 0.005m;
        _payments.Add(new SalePayment(CompanyId, Math.Round(amount, 2), method.Trim(), at, by, full));
        return Result.Success();
    }

    public Result RegisterDelivery(string receivedBy, string receivedById, DateTimeOffset at, Guid by)
    {
        if (Delivery == SaleDelivery.Delivered) return Error.Conflict("sale.already_delivered", "La venta ya fue entregada.");
        if (string.IsNullOrWhiteSpace(receivedBy) || string.IsNullOrWhiteSpace(receivedById))
            return Error.Validation("sale.receiver_required", "Indica el nombre y la cédula de quien retira.");
        Delivery = SaleDelivery.Delivered;
        DeliveredAt = at;
        ReceivedBy = receivedBy.Trim();
        ReceivedById = receivedById.Trim();
        DeliveredByUserId = by;
        return Result.Success();
    }

    public Result AddNotice(string channel, string to, string note, DateTimeOffset at, Guid by)
    {
        if (Delivery == SaleDelivery.Delivered) return Error.Conflict("sale.already_delivered", "La venta ya fue entregada.");
        _notices.Add(new SaleNotice(CompanyId, channel, to, note, at, by));
        return Result.Success();
    }

    /// <summary>Respuesta del cliente al recordatorio. No cambia el estado: sigue pendiente hasta registrar la entrega.</summary>
    public Result RecordResponse(string channel, string response, DateOnly? pickupOn, DateTimeOffset at, Guid by)
    {
        if (Delivery == SaleDelivery.Delivered) return Error.Conflict("sale.already_delivered", "La venta ya fue entregada.");
        CustomerResponse = (string.IsNullOrWhiteSpace(response) ? "Confirmó retiro" : response.Trim())
                           + (pickupOn is { } day ? $" · retirará el {day:dd/MM/yyyy}" : "");
        if (pickupOn is not null) PickupOn = pickupOn;
        _notices.Add(new SaleNotice(CompanyId, channel, "Cliente", "Contacto registrado: " + CustomerResponse, at, by));
        return Result.Success();
    }

    [GeneratedRegex(@"(\d+)\s*d[ií]as", RegexOptions.IgnoreCase)]
    private static partial Regex CreditPattern();
}

public sealed class SaleLine : Entity, ITenantEntity
{
    private SaleLine() { }

    internal SaleLine(Guid companyId, Guid productId, int quantity, decimal unitPrice, List<string> serials)
    {
        CompanyId = companyId;
        ProductId = productId;
        Quantity = quantity;
        UnitPrice = unitPrice;
        Serials = serials;
    }

    public Guid CompanyId { get; private set; }
    public Guid ProductId { get; private set; }
    public int Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public List<string> Serials { get; private set; } = [];
    public decimal Subtotal => Math.Round(Quantity * UnitPrice, 2);
}

public sealed class SalePayment : Entity, ITenantEntity
{
    private SalePayment() { }

    internal SalePayment(Guid companyId, decimal amount, string method, DateTimeOffset at, Guid by, bool settles)
    {
        CompanyId = companyId;
        Amount = amount;
        Method = method;
        At = at;
        ByUserId = by;
        Settles = settles;
    }

    public Guid CompanyId { get; private set; }
    public decimal Amount { get; private set; }
    public string Method { get; private set; } = "";
    public DateTimeOffset At { get; private set; }
    public Guid ByUserId { get; private set; }

    /// <summary>Verdadero si el pago dejó la factura en cero (pago completo); falso si fue un abono.</summary>
    public bool Settles { get; private set; }
}

/// <summary>Aviso o contacto con el cliente por una venta pendiente de retiro.</summary>
public sealed class SaleNotice : Entity, ITenantEntity
{
    private SaleNotice() { }

    internal SaleNotice(Guid companyId, string channel, string to, string note, DateTimeOffset at, Guid by)
    {
        CompanyId = companyId;
        Channel = channel;
        To = to;
        Note = note;
        At = at;
        ByUserId = by;
    }

    public Guid CompanyId { get; private set; }
    public string Channel { get; private set; } = "";
    public string To { get; private set; } = "";
    public string Note { get; private set; } = "";
    public DateTimeOffset At { get; private set; }
    public Guid ByUserId { get; private set; }
}
