using Nexo.Domain.Common;

namespace Nexo.Domain.Inventory;

/// <summary>Preferencias de inventario de una empresa (una fila por empresa).</summary>
public sealed class InventorySettings : TenantEntity
{
    private InventorySettings() { }

    /// <summary>Si es falso (por defecto) ningún movimiento puede dejar el stock negativo.</summary>
    public bool AllowNegativeStock { get; private set; }

    public static InventorySettings Create(Guid companyId)
    {
        var settings = new InventorySettings();
        settings.AssignCompany(companyId);
        return settings;
    }

    public void Update(bool allowNegativeStock) => AllowNegativeStock = allowNegativeStock;
}
