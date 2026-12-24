using Microsoft.EntityFrameworkCore;
using Nexo.Domain.Catalog;
using Nexo.Domain.Common;
using Nexo.Domain.Customers;
using Nexo.Domain.Identity;
using Nexo.Domain.Inventory;
using Nexo.Domain.Orders;
using Nexo.Domain.Sales;
using Nexo.Domain.Visits;
using Nexo.Domain.Calendar;
using Nexo.Domain.Team;
using Nexo.Domain.Purchasing;
using Nexo.Domain.Service;
using Nexo.Domain.Tools;
using Nexo.Domain.Support;
using Nexo.Domain.Platform;

namespace Nexo.Application.Common;

/// <summary>Caso de uso. Reemplaza a MediatR: cada caso de uso es una clase con un único método.</summary>
public interface IHandler<in TRequest, TResponse>
{
    Task<Result<TResponse>> Handle(TRequest request, CancellationToken cancellationToken);
}

/// <summary>Respuesta vacía para comandos que no devuelven datos.</summary>
public readonly record struct Done;

/// <summary>Empresa activa de la petición (claim <c>company_id</c>). Nula fuera de un espacio de trabajo.</summary>
public interface ITenantContext
{
    Guid? CompanyId { get; }
}

public interface ICurrentUser
{
    Guid? UserId { get; }
    Guid? SessionId { get; }
    string Name { get; }
    bool IsPlatformAdmin { get; }
    bool IsSupportSession { get; }
    CompanyRole? Role { get; }
    bool HasPermission(Module module, PermissionAction action) => IsSupportSession
        ? RolePermissions.SupportHas(module, action)
        : Role is { } role && RolePermissions.Has(role, module, action);
}

/// <summary>Datos operativos vistos a través de la empresa activa: filtro global de EF + RLS en PostgreSQL.</summary>
public interface IAppDbContext
{
    DbSet<Company> Companies { get; }
    DbSet<Plan> Plans { get; }
    DbSet<PlatformSettings> PlatformSettings { get; }
    DbSet<Branch> Branches { get; }
    DbSet<Location> Locations { get; }
    DbSet<CompanyMembership> Memberships { get; }
    DbSet<Invitation> Invitations { get; }
    DbSet<Product> Products { get; }
    DbSet<Customer> Customers { get; }
    DbSet<OrderNotice> OrderNotices { get; }
    DbSet<ServiceOrder> ServiceOrders { get; }
    DbSet<EquipmentType> EquipmentTypes { get; }
    DbSet<EquipmentField> EquipmentFields { get; }
    DbSet<ServiceIntake> ServiceIntakes { get; }
    DbSet<ServiceEquipmentValue> ServiceEquipmentValues { get; }
    DbSet<ServiceEquipmentSecret> ServiceEquipmentSecrets { get; }
    DbSet<ServiceIntakeImage> ServiceIntakeImages { get; }
    DbSet<DeliveryRequirement> DeliveryRequirements { get; }
    DbSet<Tool> Tools { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<UserSession> Sessions { get; }
    DbSet<SupportAccessGrant> SupportGrants { get; }
    DbSet<StockLevel> StockLevels { get; }
    DbSet<SerialUnit> SerialUnits { get; }
    DbSet<StockMovement> StockMovements { get; }
    DbSet<InventoryCount> InventoryCounts { get; }
    DbSet<StockReservation> StockReservations { get; }
    DbSet<ServiceRecipe> ServiceRecipes { get; }
    DbSet<KitTarget> KitTargets { get; }
    DbSet<KitReplenishmentRequest> KitReplenishmentRequests { get; }
    DbSet<OrderMaterial> OrderMaterials { get; }
    DbSet<InventorySettings> InventorySettings { get; }
    DbSet<ToolLoan> ToolLoans { get; }
    DbSet<FollowUp> FollowUps { get; }
    DbSet<CustomerRelationship> CustomerRelationships { get; }
    DbSet<Supplier> Suppliers { get; }
    DbSet<PurchaseOrder> PurchaseOrders { get; }
    DbSet<Reception> Receptions { get; }
    DbSet<CustomerOrder> CustomerOrders { get; }
    DbSet<Sale> Sales { get; }
    DbSet<CashRegister> CashRegisters { get; }
    DbSet<Visit> Visits { get; }
    DbSet<CalendarEvent> CalendarEvents { get; }
    DbSet<WorkTeam> Teams { get; }
    DbSet<Ticket> Tickets { get; }
    DbSet<TicketMensaje> TicketMensajes { get; }
    DbSet<TicketAdjunto> TicketAdjuntos { get; }
    DbSet<TicketEvento> TicketEventos { get; }
    DbSet<ServerError> ServerErrors { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Contexto de sistema: conexión propietaria que no aplica el filtro de empresa ni RLS. Solo para flujos de plataforma,
/// autenticación, trabajos en segundo plano y datos de ejemplo. Nunca se usa para leer datos operativos a pedido de un usuario
/// sin acotar explícitamente la empresa.
/// </summary>
public interface ISystemDbContext : IAppDbContext;

public sealed record UserSummary(Guid Id, string FullName, string Email, DateOnly? BirthDate = null);

/// <summary>Consulta de nombres de usuarios. Quien llama solo pide Ids que ya obtuvo de datos de su empresa.</summary>
public interface IUserDirectory
{
    Task<IReadOnlyDictionary<Guid, UserSummary>> GetAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken);
}

/// <summary>
/// Contenido de un correo con la plantilla de Nexo Gestión. La infraestructura lo convierte en HTML con la marca de la
/// plataforma (y de la empresa, si se indica) más una versión de texto plano.
/// </summary>
public sealed record EmailMessage(string To, string Subject, string Heading, IReadOnlyList<string> Paragraphs)
{
    /// <summary>Texto corto que los clientes de correo muestran junto al asunto.</summary>
    public string? Preheader { get; init; }
    public string? Greeting { get; init; }
    public string? ActionText { get; init; }
    public string? ActionUrl { get; init; }
    public IReadOnlyList<EmailDetail> Details { get; init; } = [];
    public string? Note { get; init; }
    public string? Footnote { get; init; }
    public EmailBrand? Brand { get; init; }
    public bool PropagateFailure { get; init; }
    public string? ReplyTo { get; init; }
    public EmailLayout Layout { get; init; }
    /// <summary>Nombre que se ve como remitente; la dirección es siempre la del servidor.</summary>
    public string? FromName { get; init; }
    public EmailTracking? Tracking { get; init; }
}

/// <summary>Diseño del correo: el general o el de las plantillas que edita el superadministrador.</summary>
public enum EmailLayout { Standard, Template }

/// <summary>Cómo se mide un correo: una imagen invisible al abrirlo y una marca en el enlace del botón.</summary>
public sealed record EmailTracking(string PixelUrl, string? ButtonUrl);

public sealed record EmailDetail(string Label, string Value);

/// <summary>Logo de la empresa (iniciales y color) para correos enviados en nombre de un espacio de trabajo.</summary>
public sealed record EmailBrand(string CompanyName, string Initials, string Background)
{
    public byte[]? Logo { get; init; }
    public string? LogoContentType { get; init; }
}

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

public static class Guard
{
    public static Error NoCompany => Error.Forbidden("tenant.required", "Selecciona un espacio de trabajo para continuar.");
}
