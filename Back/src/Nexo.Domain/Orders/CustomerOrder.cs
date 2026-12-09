using Nexo.Domain.Common;

namespace Nexo.Domain.Orders;

public enum CustomerOrderStatus { Confirmed, ReadyForDispatch, Delivered, Cancelled }

/// <summary>
/// Pedido de un cliente con reserva de stock y abonos. Las unidades reservadas no se venden a otros clientes.
/// Se cierra al facturarlo (módulo Ventas) o al cancelarlo.
/// </summary>
public sealed class CustomerOrder : TenantEntity
{
    private readonly List<CustomerOrderLine> _lines = [];
    private readonly List<OrderPayment> _payments = [];

    private CustomerOrder() { }

    public int Number { get; private set; }
    public Guid CustomerId { get; private set; }
    public DateOnly RequiredOn { get; private set; }
    public CustomerOrderStatus Status { get; private set; } = CustomerOrderStatus.Confirmed;
    public DateOnly? ScheduledDeliveryOn { get; private set; }
    public string? Notes { get; private set; }
    public Guid? SaleId { get; private set; }
    public IReadOnlyList<CustomerOrderLine> Lines => _lines;
    public IReadOnlyList<OrderPayment> Payments => _payments;

    public string Code => $"PC-{Number:D4}";
    public decimal Total => _lines.Sum(l => l.Quantity * l.UnitPrice);
    public decimal Paid => _payments.Sum(p => p.Amount);
    public decimal Balance => Total - Paid;
    public bool IsOpen => Status is CustomerOrderStatus.Confirmed or CustomerOrderStatus.ReadyForDispatch;

    public bool IsLate(DateOnly today) => IsOpen && RequiredOn < today;

    public static Result<CustomerOrder> Create(Guid companyId, int number, Guid customerId, DateOnly requiredOn, string? notes,
        IEnumerable<(Guid ProductId, int Quantity, decimal UnitPrice, int Reserved)> lines)
    {
        var order = new CustomerOrder
        {
            Number = number,
            CustomerId = customerId,
            RequiredOn = requiredOn,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
        };
        order.AssignCompany(companyId);
        foreach (var (productId, quantity, price, reserved) in lines)
        {
            if (quantity <= 0) return Error.Validation("order.quantity_invalid", "La cantidad debe ser mayor que cero.");
            if (order._lines.Any(l => l.ProductId == productId)) return Error.Validation("order.duplicated_product", "Un producto aparece dos veces.");
            order._lines.Add(new CustomerOrderLine(companyId, productId, quantity, price, Math.Clamp(reserved, 0, quantity)));
        }
        if (order._lines.Count == 0) return Error.Validation("order.empty", "Agrega al menos un producto.");
        return order;
    }

    public Result AddPayment(decimal amount, string method, DateTimeOffset at, Guid by)
    {
        if (!IsOpen) return Error.Conflict("order.closed", "El pedido ya está cerrado.");
        if (amount <= 0) return Error.Validation("order.payment_invalid", "El abono debe ser mayor que cero.");
        if (amount > Balance) return Error.Validation("order.payment_exceeds", $"El abono supera el saldo pendiente ({Balance:0.00}).");
        _payments.Add(new OrderPayment(CompanyId, amount, method.Trim(), at, by));
        return Result.Success();
    }

    /// <summary>Completa la reserva de una línea cuando llega stock.</summary>
    public void Reserve(Guid productId, int additional)
    {
        var line = _lines.FirstOrDefault(l => l.ProductId == productId);
        line?.SetReserved(Math.Min(line.Quantity, line.Reserved + Math.Max(0, additional)));
    }

    public Result MarkReady(DateOnly? scheduledOn)
    {
        if (!IsOpen) return Error.Conflict("order.closed", "El pedido ya está cerrado.");
        if (_lines.Any(l => l.Reserved < l.Quantity))
            return Error.Validation("order.not_reserved", "Reserva todas las unidades antes de marcarlo listo para despacho.");
        Status = CustomerOrderStatus.ReadyForDispatch;
        ScheduledDeliveryOn = scheduledOn;
        return Result.Success();
    }

    public Result Cancel()
    {
        if (!IsOpen) return Error.Conflict("order.closed", "El pedido ya está cerrado.");
        if (_payments.Count > 0) return Error.Conflict("order.has_payments", "El pedido tiene abonos: regístralo como venta o devuelve el dinero antes de cancelarlo.");
        Status = CustomerOrderStatus.Cancelled;
        foreach (var line in _lines) line.SetReserved(0);
        return Result.Success();
    }

    /// <summary>Lo usa Ventas al facturar el pedido: la reserva se convierte en salida de stock.</summary>
    public Result MarkDelivered(Guid saleId)
    {
        if (!IsOpen) return Error.Conflict("order.closed", "El pedido ya está cerrado.");
        Status = CustomerOrderStatus.Delivered;
        SaleId = saleId;
        foreach (var line in _lines) line.SetReserved(0);
        return Result.Success();
    }
}

public sealed class CustomerOrderLine : Entity, ITenantEntity
{
    private CustomerOrderLine() { }

    internal CustomerOrderLine(Guid companyId, Guid productId, int quantity, decimal unitPrice, int reserved)
    {
        CompanyId = companyId;
        ProductId = productId;
        Quantity = quantity;
        UnitPrice = unitPrice;
        Reserved = reserved;
    }

    public Guid CompanyId { get; private set; }
    public Guid ProductId { get; private set; }
    public int Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public int Reserved { get; private set; }

    internal void SetReserved(int reserved) => Reserved = reserved;
}

public sealed class OrderPayment : Entity, ITenantEntity
{
    private OrderPayment() { }

    internal OrderPayment(Guid companyId, decimal amount, string method, DateTimeOffset at, Guid by)
    {
        CompanyId = companyId;
        Amount = amount;
        Method = method;
        At = at;
        ByUserId = by;
    }

    public Guid CompanyId { get; private set; }
    public decimal Amount { get; private set; }
    public string Method { get; private set; } = "";
    public DateTimeOffset At { get; private set; }
    public Guid ByUserId { get; private set; }
}
