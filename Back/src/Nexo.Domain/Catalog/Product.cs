using Nexo.Domain.Common;

namespace Nexo.Domain.Catalog;

public enum ProductSource { System, Excel }

/// <summary>Qué es el artículo dentro del inventario único de la empresa.</summary>
public enum ItemKind { SaleProduct, SparePart, Supply, Tool }

/// <summary>Unidad en la que se cuenta el stock de un artículo.</summary>
public enum UnitOfMeasure { Unit, Meter, Liter, Milliliter, Gram, Syringe, Can, Roll, Box }

/// <summary>
/// Artículo del inventario de una empresa: producto de venta, repuesto, insumo o herramienta. <see cref="Cost"/> es el costo
/// promedio ponderado y <see cref="CashPrice"/> el precio de venta al cliente.
/// </summary>
public sealed class Product : TenantEntity
{
    private Product() { }

    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string Category { get; private set; } = "";
    public string Supplier { get; private set; } = "";
    public decimal Cost { get; private set; }
    public decimal CashPrice { get; private set; }
    /// <summary>Precio con tarjeta fijado a mano. Si es nulo se calcula con la regla de la empresa.</summary>
    public decimal? CardPrice { get; private set; }
    public bool TracksSerial { get; private set; }
    public decimal MinStock { get; private set; }
    /// <summary>Foto recién subida, como <c>data:</c>. Al pasar a S3 queda en <see cref="PhotoKey"/>.</summary>
    public string? Photo { get; private set; }
    public string? PhotoKey { get; private set; }
    public ItemKind Kind { get; private set; } = ItemKind.SaleProduct;
    public UnitOfMeasure Unit { get; private set; } = UnitOfMeasure.Unit;
    public bool AllowsDecimals { get; private set; }
    /// <summary>Insumo que se cobra al cliente por unidad (conector RJ45, cable por metro).</summary>
    public bool ChargedPerUnit { get; private set; }
    public bool IsActive { get; private set; } = true;
    public string? Icon { get; private set; }

    /// <summary>Se cobra al cliente cuando se usa en una orden: productos, repuestos e insumos cobrables.</summary>
    public bool IsBillable => IsBillableKind(Kind, ChargedPerUnit);

    public static bool IsBillableKind(ItemKind kind, bool chargedPerUnit) => kind switch
    {
        ItemKind.SaleProduct or ItemKind.SparePart => true,
        ItemKind.Supply => chargedPerUnit,
        _ => false,
    };

    public void SetPhoto(string? photo) => (Photo, PhotoKey) = (photo, null);

    public ProductSource Source { get; private set; }

    public static Product Create(string code, string name, string category, string supplier, decimal cost, decimal cashPrice,
        decimal? cardPrice, bool tracksSerial, decimal minStock, ProductSource source = ProductSource.System)
    {
        var product = new Product { Source = source };
        product.Update(code, name, category, supplier, cost, cashPrice, cardPrice, tracksSerial, minStock);
        return product;
    }

    public void Update(string code, string name, string category, string supplier, decimal cost, decimal cashPrice,
        decimal? cardPrice, bool tracksSerial, decimal minStock)
    {
        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();
        Category = category.Trim();
        Supplier = supplier.Trim();
        Cost = cost;
        CashPrice = cashPrice;
        CardPrice = cardPrice;
        TracksSerial = tracksSerial;
        MinStock = minStock;
    }

    /// <summary>Datos de inventario del artículo. Valida que repuestos e insumos cobrables tengan precio.</summary>
    public Result ConfigureItem(ItemKind kind, UnitOfMeasure unit, bool allowsDecimals, bool chargedPerUnit, string? icon)
    {
        var charged = kind == ItemKind.Supply && chargedPerUnit;
        if ((kind == ItemKind.SparePart || charged) && CashPrice <= 0)
            return Error.Validation("item.price_required", "Ingresa el precio al cliente: este artículo se cobra.");
        if (!allowsDecimals && MinStock != decimal.Truncate(MinStock))
            return Error.Validation("item.min_stock_decimals", "El mínimo debe ser entero para esta unidad.");
        Kind = kind;
        Unit = unit;
        AllowsDecimals = allowsDecimals;
        ChargedPerUnit = charged;
        Icon = string.IsNullOrWhiteSpace(icon) ? null : icon.Trim();
        return Result.Success();
    }

    public void SetActive(bool active) => IsActive = active;

    /// <summary>
    /// Recalcula el costo promedio ponderado con una entrada por compra. <paramref name="stockBefore"/> es el stock total
    /// antes de la entrada; si era cero o negativo, el costo pasa a ser el de la compra.
    /// </summary>
    public void ApplyPurchaseCost(decimal stockBefore, decimal quantity, decimal unitCost)
    {
        if (quantity <= 0 || unitCost < 0) return;
        Cost = stockBefore <= 0
            ? Math.Round(unitCost, 4, MidpointRounding.AwayFromZero)
            : Math.Round((stockBefore * Cost + quantity * unitCost) / (stockBefore + quantity), 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>Valida que la cantidad respete la unidad (enteros salvo que el artículo permita decimales).</summary>
    public Result ValidateQuantity(decimal quantity)
    {
        if (quantity <= 0) return Error.Validation("item.quantity_invalid", "La cantidad debe ser mayor que cero.");
        if (!AllowsDecimals && quantity != decimal.Truncate(quantity))
            return Error.Validation("item.quantity_integer", $"{Name} se cuenta en unidades enteras.");
        return Result.Success();
    }

    public decimal EffectiveCardPrice(decimal companySurchargePercent) =>
        CardPricing.Resolve(CashPrice, CardPrice, companySurchargePercent);
}

/// <summary>Regla de precio con tarjeta: si no hay precio fijo, contado + recargo de la empresa, redondeado a centavos.</summary>
public static class CardPricing
{
    public static decimal Calculate(decimal cashPrice, decimal surchargePercent) =>
        Math.Round(cashPrice * (1 + surchargePercent / 100m), 2, MidpointRounding.AwayFromZero);

    public static decimal Resolve(decimal cashPrice, decimal? cardPrice, decimal surchargePercent) =>
        cardPrice ?? Calculate(cashPrice, surchargePercent);
}
