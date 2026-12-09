using Nexo.Domain.Common;

namespace Nexo.Domain.Purchasing;

/// <summary>Proveedor de la empresa. Los productos guardan el nombre del proveedor habitual.</summary>
public sealed class Supplier : TenantEntity
{
    private Supplier() { }

    public string Name { get; private set; } = "";
    public string? TaxId { get; private set; }
    public string? ContactName { get; private set; }
    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public string PaymentTerms { get; private set; } = "Contado";

    public static Supplier Create(string name) => new() { Name = name.Trim() };

    public void Update(string name, string? taxId, string? contactName, string? email, string? phone, string paymentTerms)
    {
        Name = name.Trim();
        TaxId = Clean(taxId);
        ContactName = Clean(contactName);
        Email = Clean(email)?.ToLowerInvariant();
        Phone = Clean(phone);
        PaymentTerms = string.IsNullOrWhiteSpace(paymentTerms) ? "Contado" : paymentTerms.Trim();
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public enum PurchaseOrderStatus { Draft, Sent, PartiallyReceived, Received, Cancelled }

/// <summary>Orden de compra a un proveedor, con ubicación de recepción. Se recibe en una o varias recepciones.</summary>
public sealed class PurchaseOrder : TenantEntity
{
    private readonly List<PurchaseOrderLine> _lines = [];

    private PurchaseOrder() { }

    public int Year { get; private set; }
    public int Number { get; private set; }
    public Guid SupplierId { get; private set; }
    public Guid LocationId { get; private set; }
    public DateOnly? ExpectedOn { get; private set; }
    public PurchaseOrderStatus Status { get; private set; } = PurchaseOrderStatus.Draft;
    public DateTimeOffset? SentAt { get; private set; }
    public string? Notes { get; private set; }
    public IReadOnlyList<PurchaseOrderLine> Lines => _lines;

    public string Code => $"OC-{Year}-{Number:D4}";
    public decimal Total => _lines.Sum(l => l.Quantity * l.UnitCost);
    public bool IsOpen => Status is PurchaseOrderStatus.Sent or PurchaseOrderStatus.PartiallyReceived;

    public static Result<PurchaseOrder> Create(Guid companyId, int year, int number, Guid supplierId, Guid locationId, DateOnly? expectedOn,
        string? notes, IEnumerable<(Guid ProductId, int Quantity, decimal UnitCost)> lines)
    {
        var order = new PurchaseOrder
        {
            Year = year,
            Number = number,
            SupplierId = supplierId,
            LocationId = locationId,
            ExpectedOn = expectedOn,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
        };
        order.AssignCompany(companyId);
        foreach (var (productId, quantity, cost) in lines)
        {
            if (quantity <= 0) return Error.Validation("po.quantity_invalid", "La cantidad debe ser mayor que cero.");
            if (cost < 0) return Error.Validation("po.cost_invalid", "El costo no puede ser negativo.");
            var existing = order._lines.FirstOrDefault(l => l.ProductId == productId);
            if (existing is not null) return Error.Validation("po.duplicated_product", "Un producto aparece dos veces en la orden.");
            order._lines.Add(new PurchaseOrderLine(companyId, productId, quantity, cost));
        }
        if (order._lines.Count == 0) return Error.Validation("po.empty", "Agrega al menos un producto.");
        return order;
    }

    public Result Send(DateTimeOffset now)
    {
        if (Status != PurchaseOrderStatus.Draft) return Error.Conflict("po.not_draft", "Solo se envía una orden en borrador.");
        Status = PurchaseOrderStatus.Sent;
        SentAt = now;
        return Result.Success();
    }

    public Result Cancel()
    {
        if (Status is PurchaseOrderStatus.Received or PurchaseOrderStatus.Cancelled)
            return Error.Conflict("po.closed", "La orden ya está cerrada.");
        if (_lines.Any(l => l.Received > 0)) return Error.Conflict("po.partially_received", "No se puede cancelar una orden con recepciones.");
        Status = PurchaseOrderStatus.Cancelled;
        return Result.Success();
    }

    /// <summary>Registra unidades recibidas. No se puede recibir más de lo pendiente.</summary>
    public Result Receive(Guid productId, int quantity)
    {
        if (!IsOpen) return Error.Conflict("po.not_open", "La orden debe estar enviada para registrar recepciones.");
        var line = _lines.FirstOrDefault(l => l.ProductId == productId);
        if (line is null) return Error.Validation("po.product_not_in_order", "Ese producto no está en la orden.");
        if (quantity <= 0 || quantity > line.Pending)
            return Error.Validation("po.receive_invalid", $"Solo quedan {line.Pending} u. pendientes de ese producto.");
        line.AddReceived(quantity);
        Status = _lines.All(l => l.Pending == 0) ? PurchaseOrderStatus.Received : PurchaseOrderStatus.PartiallyReceived;
        return Result.Success();
    }
}

public sealed class PurchaseOrderLine : Entity, ITenantEntity
{
    private PurchaseOrderLine() { }

    internal PurchaseOrderLine(Guid companyId, Guid productId, int quantity, decimal unitCost)
    {
        CompanyId = companyId;
        ProductId = productId;
        Quantity = quantity;
        UnitCost = unitCost;
    }

    public Guid CompanyId { get; private set; }
    public Guid ProductId { get; private set; }
    public int Quantity { get; private set; }
    public decimal UnitCost { get; private set; }
    public int Received { get; private set; }
    public int Pending => Quantity - Received;

    internal void AddReceived(int quantity) => Received += quantity;
}

/// <summary>Ingreso de mercadería de una orden de compra a una ubicación, con series y fecha de ingreso.</summary>
public sealed class Reception : TenantEntity
{
    private readonly List<ReceptionLine> _lines = [];

    private Reception() { }

    public int Number { get; private set; }
    public Guid PurchaseOrderId { get; private set; }
    public Guid LocationId { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }
    public Guid ReceivedByUserId { get; private set; }
    public string? Document { get; private set; }
    public IReadOnlyList<ReceptionLine> Lines => _lines;

    public string Code => $"RC-{Number:D4}";

    public static Reception Create(Guid companyId, int number, Guid purchaseOrderId, Guid locationId, DateTimeOffset at, Guid by, string? document)
    {
        var reception = new Reception
        {
            Number = number,
            PurchaseOrderId = purchaseOrderId,
            LocationId = locationId,
            ReceivedAt = at,
            ReceivedByUserId = by,
            Document = string.IsNullOrWhiteSpace(document) ? null : document.Trim(),
        };
        reception.AssignCompany(companyId);
        return reception;
    }

    public void AddLine(Guid productId, int quantity, IEnumerable<string> serials) =>
        _lines.Add(new ReceptionLine(CompanyId, productId, quantity, serials));
}

public sealed class ReceptionLine : Entity, ITenantEntity
{
    private ReceptionLine() { }

    internal ReceptionLine(Guid companyId, Guid productId, int quantity, IEnumerable<string> serials)
    {
        CompanyId = companyId;
        ProductId = productId;
        Quantity = quantity;
        Serials = [.. serials];
    }

    public Guid CompanyId { get; private set; }
    public Guid ProductId { get; private set; }
    public int Quantity { get; private set; }
    public List<string> Serials { get; private set; } = [];
}
