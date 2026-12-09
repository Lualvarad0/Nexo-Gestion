using Nexo.Domain.Common;

namespace Nexo.Domain.Inventory;

/// <summary>
/// Existencia (saldo calculado) de un artículo en una ubicación. Solo la cambia el libro de movimientos
/// (<c>StockLedger</c>), en la misma transacción que el movimiento. Disponible = Cantidad − Reservada.
/// Por defecto nunca queda negativa; la empresa puede permitirlo en su configuración.
/// </summary>
public sealed class StockLevel : Entity, ITenantEntity
{
    private StockLevel() { }

    public Guid CompanyId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid LocationId { get; private set; }
    public decimal Quantity { get; private set; }
    /// <summary>Reservado para órdenes de servicio (presupuestos aprobados).</summary>
    public decimal Reserved { get; private set; }

    public decimal Available => Quantity - Reserved;

    public static StockLevel Create(Guid companyId, Guid productId, Guid locationId) =>
        new() { CompanyId = companyId, ProductId = productId, LocationId = locationId };

    public void Add(decimal quantity) => Quantity += quantity;

    /// <summary>Saca unidades del disponible. <paramref name="allowNegative"/> viene de la configuración de la empresa.</summary>
    public Result Remove(decimal quantity, string locationName, bool allowNegative = false)
    {
        if (!allowNegative && quantity > Available)
            return Error.Conflict("stock.insufficient", $"Solo hay {StockFormat.Quantity(Math.Max(0, Available))} disponibles en {locationName}.");
        Quantity -= quantity;
        return Result.Success();
    }

    public Result Reserve(decimal quantity, string locationName)
    {
        if (quantity <= 0) return Error.Validation("stock.quantity_invalid", "La cantidad debe ser mayor que cero.");
        if (quantity > Available)
            return Error.Conflict("stock.insufficient", $"Solo hay {StockFormat.Quantity(Math.Max(0, Available))} disponibles en {locationName}.");
        Reserved += quantity;
        return Result.Success();
    }

    public void Release(decimal quantity) => Reserved = Math.Max(0, Reserved - quantity);

    public void Set(decimal quantity, bool allowNegative = false) => Quantity = allowNegative ? quantity : Math.Max(0, quantity);
}

public static class StockFormat
{
    /// <summary>Cantidad sin ceros de más: 2, 0.25, 1.4.</summary>
    public static string Quantity(decimal value) =>
        value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
}

public enum SerialStatus { InStock, Sold, Removed }

/// <summary>Unidad identificada por número de serie (productos que se controlan por serie).</summary>
public sealed class SerialUnit : Entity, ITenantEntity
{
    private SerialUnit() { }

    public Guid CompanyId { get; private set; }
    public Guid ProductId { get; private set; }
    public string Serial { get; private set; } = "";
    public Guid? LocationId { get; private set; }
    public SerialStatus Status { get; private set; }

    public static SerialUnit Create(Guid companyId, Guid productId, string serial, Guid locationId) => new()
    {
        CompanyId = companyId,
        ProductId = productId,
        Serial = serial.Trim().ToUpperInvariant(),
        LocationId = locationId,
        Status = SerialStatus.InStock,
    };

    public void MoveTo(Guid locationId) => LocationId = locationId;

    public void Release(SerialStatus status)
    {
        Status = status;
        LocationId = null;
    }
}

/// <summary>
/// Tipo de movimiento del libro. Equivalencias con el diseño: Entry = Entrada por compra, ServiceUse = Salida a orden
/// (repuesto), SupplyUse = Consumo de insumo, Sale = Venta en mostrador, Adjustment = Ajuste por conteo.
/// Reserve / ReleaseReservation no cambian la cantidad: solo la parte reservada.
/// </summary>
public enum MovementType { Entry, Exit, Transfer, Sale, Adjustment, ServiceUse, SupplyUse, Reserve, ReleaseReservation, Return }

/// <summary>Registro inmutable de un movimiento de inventario (kardex).</summary>
public sealed class StockMovement : Entity, ITenantEntity
{
    private StockMovement() { }

    public Guid CompanyId { get; private set; }
    public MovementType Type { get; private set; }
    public Guid ProductId { get; private set; }
    /// <summary>Unidades movidas. En los ajustes puede ser negativa (faltante).</summary>
    public decimal Quantity { get; private set; }
    public Guid? ServiceOrderId { get; private set; }
    public Guid? VisitId { get; private set; }

    public StockMovement ForOrder(Guid? serviceOrderId, Guid? visitId)
    {
        ServiceOrderId = serviceOrderId;
        VisitId = visitId;
        return this;
    }
    public Guid? FromLocationId { get; private set; }
    public Guid? ToLocationId { get; private set; }
    public string Reason { get; private set; } = "";
    public string? Reference { get; private set; }
    public decimal? UnitCost { get; private set; }
    public List<string> Serials { get; private set; } = [];
    public DateTimeOffset At { get; private set; }
    public Guid? ByUserId { get; private set; }

    public static StockMovement Create(Guid companyId, MovementType type, Guid productId, decimal quantity, Guid? from, Guid? to,
        string reason, string? reference, decimal? unitCost, IEnumerable<string> serials, DateTimeOffset at, Guid? by) => new()
    {
        CompanyId = companyId,
        Type = type,
        ProductId = productId,
        Quantity = quantity,
        FromLocationId = from,
        ToLocationId = to,
        Reason = reason.Trim(),
        Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim(),
        UnitCost = unitCost,
        Serials = [.. serials],
        At = at,
        ByUserId = by,
    };
}

public enum CountStatus { Counting, InReview, Approved, Scheduled, Cancelled }

/// <summary>Toma de inventario físico de una ubicación. Las diferencias se ajustan solo al aprobarla.</summary>
public sealed class InventoryCount : TenantEntity
{
    private readonly List<InventoryCountLine> _lines = [];

    private InventoryCount() { }

    public int Number { get; private set; }
    public Guid LocationId { get; private set; }
    public Guid CounterUserId { get; private set; }
    public bool Blind { get; private set; }
    public CountStatus Status { get; private set; } = CountStatus.Counting;
    public DateOnly? ScheduledFor { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public Guid StartedByUserId { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public Guid? ReviewedByUserId { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public Guid? ApprovedByUserId { get; private set; }
    public IReadOnlyList<InventoryCountLine> Lines => _lines;

    public string Code => $"TI-{Number:D4}";

    public static InventoryCount Start(Guid companyId, int number, Guid locationId, Guid counter, bool blind,
        IEnumerable<(Guid ProductId, decimal Expected)> lines, Guid by, DateTimeOffset now)
    {
        var count = new InventoryCount
        {
            Number = number,
            LocationId = locationId,
            CounterUserId = counter,
            Blind = blind,
            StartedAt = now,
            StartedByUserId = by,
        };
        count.AssignCompany(companyId);
        foreach (var (productId, expected) in lines)
            count._lines.Add(new InventoryCountLine(companyId, productId, expected));
        return count;
    }

    public void Schedule(DateOnly date)
    {
        ScheduledFor = date;
        Status = CountStatus.Scheduled;
    }

    public void BeginScheduled(IEnumerable<(Guid ProductId, decimal Expected)> lines, DateTimeOffset now)
    {
        foreach (var (productId, expected) in lines)
            _lines.Add(new InventoryCountLine(CompanyId, productId, expected));
        StartedAt = now;
        Status = CountStatus.Counting;
    }

    public void CancelScheduled()
    {
        Status = CountStatus.Cancelled;
    }

    public Result SetCounted(Guid productId, decimal? counted, string? explanation)
    {
        if (Status != CountStatus.Counting) return Error.Conflict("count.closed", "La toma ya se envió a revisión.");
        if (counted is < 0) return Error.Validation("count.negative", "La cantidad contada no puede ser negativa.");
        var line = _lines.FirstOrDefault(l => l.ProductId == productId);
        if (line is null) return Error.NotFound("count.line_not_found", "Ese producto no está en la toma.");
        line.Set(counted, explanation);
        return Result.Success();
    }

    public Result SubmitForReview(Guid by, DateTimeOffset now)
    {
        if (Status != CountStatus.Counting) return Error.Conflict("count.closed", "La toma ya se envió a revisión.");
        if (_lines.Any(l => l.Counted is null)) return Error.Validation("count.pending_lines", "Cuenta todas las líneas primero.");
        var unexplained = _lines.Count(l => l.Difference != 0 && string.IsNullOrWhiteSpace(l.Explanation));
        if (unexplained > 0)
            return Error.Validation("count.explain_differences", $"Explica {unexplained} diferencia(s) antes de enviar.");
        Status = CountStatus.InReview;
        ReviewedAt = now;
        ReviewedByUserId = by;
        return Result.Success();
    }

    public Result Approve(Guid by, DateTimeOffset now)
    {
        if (Status != CountStatus.InReview) return Error.Conflict("count.not_in_review", "La toma debe estar en revisión para aprobarla.");
        if (ScheduledFor.HasValue && (by == CounterUserId || by == ReviewedByUserId))
            return Error.Forbidden("count.separation", "El conteo programado debe aprobarlo otra persona.");
        Status = CountStatus.Approved;
        ApprovedAt = now;
        ApprovedByUserId = by;
        return Result.Success();
    }
}

public sealed class InventoryCountLine : Entity, ITenantEntity
{
    private InventoryCountLine() { }

    internal InventoryCountLine(Guid companyId, Guid productId, decimal expected)
    {
        CompanyId = companyId;
        ProductId = productId;
        Expected = expected;
    }

    public Guid CompanyId { get; private set; }
    public Guid ProductId { get; private set; }
    public decimal Expected { get; private set; }
    public decimal? Counted { get; private set; }
    public string? Explanation { get; private set; }

    public decimal Difference => Counted is { } c ? c - Expected : 0;

    internal void Set(decimal? counted, string? explanation)
    {
        Counted = counted;
        Explanation = string.IsNullOrWhiteSpace(explanation) ? null : explanation.Trim();
    }
}
