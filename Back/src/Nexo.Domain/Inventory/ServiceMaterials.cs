using Nexo.Domain.Common;

namespace Nexo.Domain.Inventory;

public enum ReservationStatus { Active, Consumed, Released }

/// <summary>Stock apartado para una orden de servicio (al aprobar el presupuesto). Sube <c>StockLevel.Reserved</c>.</summary>
public sealed class StockReservation : Entity, ITenantEntity
{
    private StockReservation() { }

    public Guid CompanyId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid LocationId { get; private set; }
    public Guid ServiceOrderId { get; private set; }
    public decimal Quantity { get; private set; }
    public ReservationStatus Status { get; private set; } = ReservationStatus.Active;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }

    public static StockReservation Create(Guid companyId, Guid productId, Guid locationId, Guid serviceOrderId, decimal quantity,
        DateTimeOffset now) => new()
    {
        CompanyId = companyId,
        ProductId = productId,
        LocationId = locationId,
        ServiceOrderId = serviceOrderId,
        Quantity = quantity,
        CreatedAt = now,
    };

    public Result Close(ReservationStatus status, DateTimeOffset now)
    {
        if (Status != ReservationStatus.Active) return Error.Conflict("reservation.closed", "La reserva ya no está activa.");
        if (status == ReservationStatus.Active) return Error.Validation("reservation.invalid", "Estado de reserva inválido.");
        Status = status;
        ClosedAt = now;
        return Result.Success();
    }
}

/// <summary>Consumo sugerido («receta») de un tipo de servicio: qué insumos y repuestos se usan normalmente.</summary>
public sealed class ServiceRecipe : TenantEntity
{
    private readonly List<ServiceRecipeLine> _lines = [];

    private ServiceRecipe() { }

    public string ServiceType { get; private set; } = "";
    public IReadOnlyList<ServiceRecipeLine> Lines => _lines;

    public static ServiceRecipe Create(Guid companyId, string serviceType)
    {
        var recipe = new ServiceRecipe { ServiceType = serviceType.Trim() };
        recipe.AssignCompany(companyId);
        return recipe;
    }

    public Result Update(string serviceType, IEnumerable<(Guid ProductId, decimal Quantity)> lines)
    {
        if (string.IsNullOrWhiteSpace(serviceType))
            return Error.Validation("recipe.type_required", "Escribe el tipo de servicio.");
        var list = lines.ToList();
        if (list.Any(l => l.Quantity <= 0)) return Error.Validation("recipe.quantity_invalid", "Las cantidades deben ser mayores que cero.");
        if (list.Select(l => l.ProductId).Distinct().Count() != list.Count)
            return Error.Validation("recipe.duplicated", "Hay artículos repetidos en la receta.");
        ServiceType = serviceType.Trim();
        _lines.Clear();
        foreach (var (productId, quantity) in list) _lines.Add(new ServiceRecipeLine(CompanyId, productId, quantity));
        return Result.Success();
    }
}

public sealed class ServiceRecipeLine : Entity, ITenantEntity
{
    private ServiceRecipeLine() { }

    internal ServiceRecipeLine(Guid companyId, Guid productId, decimal quantity)
    {
        CompanyId = companyId;
        ProductId = productId;
        Quantity = quantity;
    }

    public Guid CompanyId { get; private set; }
    public Guid ProductId { get; private set; }
    public decimal Quantity { get; private set; }
}

/// <summary>Cantidad ideal de un artículo en el kit de un técnico.</summary>
public sealed class KitTarget : Entity, ITenantEntity
{
    private KitTarget() { }

    public Guid CompanyId { get; private set; }
    public Guid LocationId { get; private set; }
    public Guid ProductId { get; private set; }
    public decimal IdealQuantity { get; private set; }

    public static KitTarget Create(Guid companyId, Guid locationId, Guid productId, decimal ideal) =>
        new() { CompanyId = companyId, LocationId = locationId, ProductId = productId, IdealQuantity = ideal };

    public void SetIdeal(decimal ideal) => IdealQuantity = Math.Max(0, ideal);
}

public enum ReplenishmentStatus { Pending, Done, Cancelled }

/// <summary>Solicitud de un técnico para que bodega reponga su kit (se atiende con un traspaso).</summary>
public sealed class KitReplenishmentRequest : Entity, ITenantEntity
{
    private KitReplenishmentRequest() { }

    public Guid CompanyId { get; private set; }
    public Guid LocationId { get; private set; }
    public Guid RequestedByUserId { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public ReplenishmentStatus Status { get; private set; } = ReplenishmentStatus.Pending;
    /// <summary>Artículos y cantidades faltantes en JSON: [{"productId":…,"quantity":…}].</summary>
    public string Lines { get; private set; } = "[]";
    public string? Note { get; private set; }

    public static KitReplenishmentRequest Create(Guid companyId, Guid locationId, Guid by, DateTimeOffset now, string lines, string? note) =>
        new()
        {
            CompanyId = companyId,
            LocationId = locationId,
            RequestedByUserId = by,
            RequestedAt = now,
            Lines = lines,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
        };

    public void Close(ReplenishmentStatus status) => Status = status;
}

/// <summary>
/// Material usado en una orden de servicio o en una visita. Mientras no se confirma es un borrador que no mueve stock;
/// al confirmar se congela el costo y se descuenta de su ubicación.
/// </summary>
public sealed class OrderMaterial : Entity, ITenantEntity
{
    private OrderMaterial() { }
    public Guid CompanyId { get; private set; }
    public Guid? ServiceOrderId { get; private set; }
    public Guid? VisitId { get; private set; }
    public Guid? ProductId { get; private set; }
    public Guid? LocationId { get; private set; }
    public string Description { get; private set; } = "";
    public bool Labor { get; private set; }
    public bool ImportedPart { get; private set; }

    public static OrderMaterial BudgetLine(Guid company, Guid order, bool labor, string description,
        decimal quantity, decimal price, Guid? product = null, Guid? location = null) => new()
    {
        CompanyId = company, ServiceOrderId = order, Description = description, Labor = labor,
        Quantity = quantity, UnitPrice = price, Charged = true, ProductId = product, LocationId = location
    };

    internal static OrderMaterial Historical(Guid company, Guid order, Guid product, int quantity, Guid by, DateTimeOffset at) =>
        new() { CompanyId = company, ServiceOrderId = order, ProductId = product, Quantity = quantity,
            Confirmed = true, ConfirmedAt = at, ConfirmedByUserId = by, ImportedPart = true };

    internal void Increase(int quantity) => Quantity += quantity;
    public void Locate(Guid location) => LocationId = location;
    public decimal Quantity { get; private set; }
    /// <summary>Costo unitario. Se congela al confirmar.</summary>
    public decimal UnitCost { get; private set; }
    /// <summary>Precio unitario al cliente (si se cobra).</summary>
    public decimal UnitPrice { get; private set; }
    public bool Charged { get; private set; }
    public bool Suggested { get; private set; }
    public bool Confirmed { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }
    public Guid? ConfirmedByUserId { get; private set; }

    public decimal TotalCost => Math.Round(Quantity * UnitCost, 2, MidpointRounding.AwayFromZero);
    public decimal TotalPrice => Charged ? Math.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero) : 0;

    public static Result<OrderMaterial> Draft(Guid companyId, Guid? serviceOrderId, Guid? visitId, Guid productId, Guid locationId,
        decimal quantity, decimal unitCost, decimal unitPrice, bool charged, bool suggested)
    {
        if (serviceOrderId is null && visitId is null)
            return Error.Validation("material.owner_required", "El material debe pertenecer a una orden o a una visita.");
        if (quantity <= 0) return Error.Validation("material.quantity_invalid", "La cantidad debe ser mayor que cero.");
        return new OrderMaterial
        {
            CompanyId = companyId,
            ServiceOrderId = serviceOrderId,
            VisitId = visitId,
            ProductId = productId,
            LocationId = locationId,
            Quantity = quantity,
            UnitCost = unitCost,
            UnitPrice = charged ? unitPrice : 0,
            Charged = charged,
            Suggested = suggested,
        };
    }

    public Result Change(decimal quantity, Guid locationId, decimal unitPrice, bool charged)
    {
        if (Confirmed) return Error.Conflict("material.confirmed", "Los materiales ya se confirmaron; corrige con un ajuste.");
        if (quantity <= 0) return Error.Validation("material.quantity_invalid", "La cantidad debe ser mayor que cero.");
        Quantity = quantity;
        LocationId = locationId;
        Charged = charged;
        UnitPrice = charged ? unitPrice : 0;
        return Result.Success();
    }

    public Result Confirm(decimal frozenUnitCost, Guid by, DateTimeOffset now)
    {
        if (Confirmed) return Error.Conflict("material.confirmed", "Los materiales ya se confirmaron.");
        UnitCost = frozenUnitCost;
        Confirmed = true;
        ConfirmedAt = now;
        ConfirmedByUserId = by;
        return Result.Success();
    }
}

/// <summary>Resumen económico de los materiales: lo que paga el cliente, lo que le cuestan al taller y el margen.</summary>
public sealed record MaterialsSummary(decimal ChargedMaterials, decimal Labor, decimal CustomerTotal, decimal MaterialsCost, decimal Margin)
{
    public static MaterialsSummary Of(IEnumerable<OrderMaterial> lines, decimal labor)
    {
        var list = lines.ToList();
        var charged = list.Sum(l => l.TotalPrice);
        var cost = list.Sum(l => l.TotalCost);
        var total = charged + labor;
        return new MaterialsSummary(charged, labor, total, cost, total - cost);
    }
}
