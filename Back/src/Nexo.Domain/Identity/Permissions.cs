namespace Nexo.Domain.Identity;

/// <summary>Roles estándar dentro de una empresa (prototipo: «Roles y permisos»).</summary>
public enum CompanyRole
{
    CompanyOwner,
    CompanyAdmin,
    GeneralManager,
    Supervisor,
    Sales,
    Inventory,
    Technician,
    FieldStaff,
    ReadOnly,
}

/// <summary>Módulos de la aplicación. Quien no tiene «Ver» en un módulo no lo ve en el menú ni puede abrirlo.</summary>
public enum Module
{
    Home,
    Calendar,
    Inventory,
    Tools,
    Purchases,
    CustomerOrders,
    Sales,
    Customers,
    Service,
    Visits,
    Reports,
    Team,
    Settings,
}

/// <summary>Acciones de permiso. Se llama así (y no «Action») para no chocar con <see cref="System.Action"/>.</summary>
[Flags]
public enum PermissionAction
{
    None = 0,
    View = 1,
    Create = 2,
    Edit = 4,
    Approve = 8,
    Delete = 16,
    Export = 32,
    VerSecretosEquipo = 64,
    Deliver = 128,
}

/// <summary>Matriz estándar de permisos por rol, módulo y acción. Fuente: prototipo v5 (DEF).</summary>
public static class RolePermissions
{
    private const PermissionAction V = PermissionAction.View;
    private const PermissionAction C = PermissionAction.Create;
    private const PermissionAction E = PermissionAction.Edit;
    private const PermissionAction A = PermissionAction.Approve;
    private const PermissionAction D = PermissionAction.Delete;
    private const PermissionAction X = PermissionAction.Export;

    private static readonly PermissionAction All = V | C | E | A | D | X;

    private static readonly IReadOnlyDictionary<CompanyRole, IReadOnlyDictionary<Module, PermissionAction>> Matrix =
        new Dictionary<CompanyRole, IReadOnlyDictionary<Module, PermissionAction>>
        {
            [CompanyRole.CompanyOwner] = AllModules(All),
            [CompanyRole.CompanyAdmin] = AllModules(All),
            [CompanyRole.GeneralManager] = Override(AllModules(V | C | E | A | X),
                (Module.Team, V | C | E | A),
                (Module.Settings, V | C | E)),
            [CompanyRole.Supervisor] = Of(
                (Module.Home, V), (Module.Calendar, V | C | E), (Module.Inventory, V | C | E | A), (Module.Tools, V | C | E | A),
                (Module.Purchases, V | C | E | A), (Module.CustomerOrders, V | C | E | A), (Module.Sales, V | C | E | A),
                (Module.Customers, V | C | E), (Module.Service, V | C | E | A), (Module.Visits, V | C | E | A),
                (Module.Reports, V | X), (Module.Team, V)),
            [CompanyRole.Sales] = Of(
                (Module.Service, V),
                (Module.Home, V), (Module.Calendar, V | C), (Module.Sales, V | C | E), (Module.Customers, V | C | E),
                (Module.CustomerOrders, V | C | E), (Module.Visits, V | C)),
            [CompanyRole.Inventory] = Of(
                (Module.Home, V), (Module.Calendar, V | C), (Module.Inventory, V | C | E), (Module.Tools, V | C | E),
                (Module.Purchases, V | C | E)),
            [CompanyRole.Technician] = Of(
                (Module.Home, V), (Module.Calendar, V | C), (Module.Service, V | C | E), (Module.Tools, V | C | E | D)),
            [CompanyRole.FieldStaff] = Of(
                (Module.Home, V), (Module.Calendar, V | C), (Module.Visits, V | C | E), (Module.Service, V)),
            [CompanyRole.ReadOnly] = Of(
                (Module.Home, V), (Module.Calendar, V), (Module.Reports, V | X)),
        };

    public static PermissionAction For(CompanyRole role, Module module) =>
        Matrix.TryGetValue(role, out var modules) && modules.TryGetValue(module, out var actions) ? actions : PermissionAction.None;

    public static bool Has(CompanyRole role, Module module, PermissionAction action) =>
        action == PermissionAction.Deliver
            ? module == Module.Service && role is CompanyRole.CompanyOwner or CompanyRole.CompanyAdmin or CompanyRole.Sales
            : action == PermissionAction.VerSecretosEquipo
            ? module == Module.Service && role is CompanyRole.CompanyOwner or CompanyRole.CompanyAdmin or CompanyRole.Supervisor or CompanyRole.Technician
            : action != PermissionAction.None && (For(role, module) & action) == action;

    /// <summary>Permisos de una sesión de soporte auditado: solo lectura en todos los módulos.</summary>
    public static bool SupportHas(Module module, PermissionAction action) => action == PermissionAction.View;

    /// <summary>Lista plana «Module.Action» para el cliente (menú y botones). La API vuelve a validar cada llamada.</summary>
    public static IReadOnlyList<string> Flatten(CompanyRole role) =>
        [.. Enum.GetValues<Module>().SelectMany(m => Enum.GetValues<PermissionAction>()
            .Where(a => a != PermissionAction.None && Has(role, m, a))
            .Select(a => $"{m}.{a}"))];

    public static IReadOnlyList<string> EditableExceptions { get; } =
        [.. Enum.GetValues<Module>().Where(m => m is Module.Service or Module.Inventory or Module.Tools or Module.Customers
            or Module.Sales or Module.CustomerOrders or Module.Purchases or Module.Calendar or Module.Reports)
            .SelectMany(m => Enum.GetValues<PermissionAction>().Where(a => a is not (PermissionAction.None or PermissionAction.Deliver or PermissionAction.VerSecretosEquipo))
                .Select(a => $"{m}.{a}"))];

    public static IReadOnlyList<string> Effective(CompanyRole role, IReadOnlyDictionary<string, bool>? exceptions)
    {
        var result = Flatten(role).ToHashSet();
        if (exceptions is null) return Flatten(role);
        foreach (var (permission, allowed) in exceptions)
        {
            if (!EditableExceptions.Contains(permission)) continue;
            if (allowed) result.Add(permission);
            else result.Remove(permission);
        }
        foreach (var module in Enum.GetValues<Module>())
        {
            if (exceptions.GetValueOrDefault($"{module}.View", true) == false)
                result.RemoveWhere(permission => permission.StartsWith($"{module}.", StringComparison.Ordinal));
        }
        return result.Order(StringComparer.Ordinal).ToArray();
    }

    public static IReadOnlyList<string> FlattenSupport() =>
        [.. Enum.GetValues<Module>().Select(m => $"{m}.{PermissionAction.View}")];

    private static Dictionary<Module, PermissionAction> AllModules(PermissionAction actions) =>
        Enum.GetValues<Module>().ToDictionary(m => m, _ => actions);

    private static Dictionary<Module, PermissionAction> Of(params (Module Module, PermissionAction Actions)[] entries) =>
        entries.ToDictionary(e => e.Module, e => e.Actions);

    private static Dictionary<Module, PermissionAction> Override(Dictionary<Module, PermissionAction> source,
        params (Module Module, PermissionAction Actions)[] entries)
    {
        foreach (var (module, actions) in entries) source[module] = actions;
        return source;
    }
}
