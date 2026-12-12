using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;

namespace Nexo.Application.Inventory;

/// <summary>
/// Reglas de acceso del inventario de taller.
/// <list type="bullet">
/// <item>Ver stock: quien ve Inventario, Herramientas o Servicio técnico (incluye al técnico).</item>
/// <item>Gestionar (entradas, ajustes, traspasos, precios, recetas, kits): quien edita Inventario
/// (propietario, administrador, gerente, supervisor y el rol Inventario, que hace de «Bodega»).</item>
/// <item>Ver costos y valor del stock: los mismos que gestionan. El técnico no los ve.</item>
/// <item>Herramientas: el técnico presta o devuelve a su nombre; mantenimiento y baja los hace quien gestiona o aprueba
/// Herramientas.</item>
/// </list>
/// </summary>
public sealed class InventoryAccess(ITenantContext tenant, ICurrentUser user)
{
    public static Error Denied { get; } = Error.Forbidden("inventory.forbidden", "No tienes permiso para esta acción de inventario.");

    public Guid? CompanyId => tenant.CompanyId;
    public Guid? UserId => user.UserId;
    public bool Active => tenant.CompanyId.HasValue && user.UserId.HasValue;
    private bool Writable => Active && !user.IsSupportSession;

    private bool Has(Module module, PermissionAction action) =>
        user.HasPermission(module, action);

    public bool CanView => Active && (Has(Module.Inventory, PermissionAction.View) || Has(Module.Tools, PermissionAction.View) ||
                                      Has(Module.Service, PermissionAction.View) || Has(Module.Visits, PermissionAction.View));
    public bool CanManage => Writable && Has(Module.Inventory, PermissionAction.Edit);
    public bool CanSeeCosts => Active && Has(Module.Inventory, PermissionAction.Edit);
    public bool CanManageTools => Writable && (Has(Module.Inventory, PermissionAction.Edit) || Has(Module.Tools, PermissionAction.Approve));
    public bool CanUseTools => Writable && Has(Module.Tools, PermissionAction.Edit);
    public bool CanPrice(Nexo.Domain.Service.ServiceOrder order) =>
        user.Role != CompanyRole.Technician || order.QuoteState is null or "Borrador" && order.QuoteToken == null;

    public bool CanUseMaterials => Writable && (Has(Module.Service, PermissionAction.Edit) || Has(Module.Visits, PermissionAction.Edit));
    /// <summary>Puede registrar materiales en órdenes ajenas (no solo en las suyas).</summary>
    public bool CanUseAnyOrder => Writable && (Has(Module.Service, PermissionAction.Approve) || Has(Module.Inventory, PermissionAction.Edit));
}
