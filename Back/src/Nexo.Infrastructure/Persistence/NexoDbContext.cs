using System.Linq.Expressions;
using System.Reflection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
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
using Nexo.Domain.Platform;
using Nexo.Domain.Service;
using Nexo.Domain.Tools;
using Nexo.Domain.Support;
using Nexo.Infrastructure.Identity;

namespace Nexo.Infrastructure.Persistence;

public static class QueryFilters
{
    public const string Tenant = "Tenant";
    public const string SoftDelete = "SoftDelete";
}

/// <summary>
/// Contexto único de EF Core. Se registra dos veces:
/// <list type="bullet">
/// <item>De empresa (<see cref="IAppDbContext"/>): rol <c>nexo_app</c> sin privilegios, filtro global por empresa y RLS.</item>
/// <item>De sistema (<see cref="ISystemDbContext"/>): rol propietario, sin filtro de empresa. Solo para plataforma,
/// autenticación, trabajos y datos de ejemplo.</item>
/// </list>
/// </summary>
public sealed record SystemHealthSnapshot(string Service, string State, long Ms, DateTimeOffset At, string Build);

public sealed class NexoDbContext : IdentityUserContext<AppUser, Guid>, ISystemDbContext
{
    private readonly ITenantContext? _tenant;

    public NexoDbContext(DbContextOptions<NexoDbContext> options, ITenantContext tenant) : base(options) => _tenant = tenant;

    internal NexoDbContext(DbContextOptions<NexoDbContext> options, ITenantContext? tenant, bool bypassTenant) : base(options)
    {
        _tenant = tenant;
        BypassTenant = bypassTenant;
    }

    /// <summary>True solo en el contexto de sistema.</summary>
    public bool BypassTenant { get; }

    /// <summary>Empresa activa. Los filtros globales la leen en cada consulta (EF la parametriza por instancia).</summary>
    public Guid? CurrentCompanyId => _tenant?.CompanyId;

    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<PlatformSettings> PlatformSettings => Set<PlatformSettings>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<CompanyMembership> Memberships => Set<CompanyMembership>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<OrderNotice> OrderNotices => Set<OrderNotice>();
    public DbSet<ServiceOrder> ServiceOrders => Set<ServiceOrder>();
    public DbSet<EquipmentType> EquipmentTypes => Set<EquipmentType>();
    public DbSet<EquipmentField> EquipmentFields => Set<EquipmentField>();
    public DbSet<ServiceIntake> ServiceIntakes => Set<ServiceIntake>();
    public DbSet<ServiceEquipmentValue> ServiceEquipmentValues => Set<ServiceEquipmentValue>();
    public DbSet<ServiceEquipmentSecret> ServiceEquipmentSecrets => Set<ServiceEquipmentSecret>();
    public DbSet<ServiceIntakeImage> ServiceIntakeImages => Set<ServiceIntakeImage>();
    public DbSet<DeliveryRequirement> DeliveryRequirements => Set<DeliveryRequirement>();
    public DbSet<Tool> Tools => Set<Tool>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<UserSession> Sessions => Set<UserSession>();
    public DbSet<SupportAccessGrant> SupportGrants => Set<SupportAccessGrant>();
    public DbSet<StockLevel> StockLevels => Set<StockLevel>();
    public DbSet<SerialUnit> SerialUnits => Set<SerialUnit>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<InventoryCount> InventoryCounts => Set<InventoryCount>();
    public DbSet<StockReservation> StockReservations => Set<StockReservation>();
    public DbSet<ServiceRecipe> ServiceRecipes => Set<ServiceRecipe>();
    public DbSet<KitTarget> KitTargets => Set<KitTarget>();
    public DbSet<KitReplenishmentRequest> KitReplenishmentRequests => Set<KitReplenishmentRequest>();
    public DbSet<OrderMaterial> OrderMaterials => Set<OrderMaterial>();
    public DbSet<InventorySettings> InventorySettings => Set<InventorySettings>();
    public DbSet<ToolLoan> ToolLoans => Set<ToolLoan>();
    public DbSet<FollowUp> FollowUps => Set<FollowUp>();
    public DbSet<CustomerRelationship> CustomerRelationships => Set<CustomerRelationship>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<Reception> Receptions => Set<Reception>();
    public DbSet<CustomerOrder> CustomerOrders => Set<CustomerOrder>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<CashRegister> CashRegisters => Set<CashRegister>();
    public DbSet<Visit> Visits => Set<Visit>();
    public DbSet<CalendarEvent> CalendarEvents => Set<CalendarEvent>();
    public DbSet<WorkTeam> Teams => Set<WorkTeam>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketMensaje> TicketMensajes => Set<TicketMensaje>();
    public DbSet<TicketAdjunto> TicketAdjuntos => Set<TicketAdjunto>();
    public DbSet<TicketEvento> TicketEventos => Set<TicketEvento>();
    public DbSet<ServerError> ServerErrors => Set<ServerError>();
    public DbSet<UserDashboardLayout> DashboardLayouts => Set<UserDashboardLayout>();
    public DbSet<CompanyOnboarding> CompanyOnboardings => Set<CompanyOnboarding>();
    public DbSet<UserAlertPreferences> AlertPreferences => Set<UserAlertPreferences>();
    public DbSet<EmailTemplateVersion> EmailTemplates => Set<EmailTemplateVersion>();
    public DbSet<EmailDelivery> EmailDeliveries => Set<EmailDelivery>();
    public DbSet<BackupDownload> BackupDownloads => Set<BackupDownload>();
    public DbSet<PlatformSection> PlatformSections => Set<PlatformSection>();
    public DbSet<PlatformAlert> PlatformAlerts => Set<PlatformAlert>();
    public DbSet<PlatformUserSetting> PlatformUserSettings => Set<PlatformUserSetting>();
    public DbSet<AuditSeal> AuditSeals => Set<AuditSeal>();
    public DbSet<AuditCheck> AuditChecks => Set<AuditCheck>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<decimal>().HavePrecision(14, 2);
        foreach (var enumType in typeof(Company).Assembly.GetTypes().Where(t => t.IsEnum && t.GetCustomAttribute<FlagsAttribute>() is null))
        {
            builder.Properties(enumType).HaveConversion<string>().HaveMaxLength(40);
            builder.Properties(typeof(Nullable<>).MakeGenericType(enumType)).HaveConversion<string>().HaveMaxLength(40);
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<SystemHealthSnapshot>(b =>
        {
            b.ToTable("system_health_snapshots");
            b.HasKey(x => new { x.At, x.Service });
        });
        builder.Entity<OrderNotice>(b =>
        {
            b.ToTable("order_notices");
            b.HasIndex(n => new { n.CompanyId, n.ProviderId }).IsUnique();
            b.Property(n => n.Read).IsConcurrencyToken();
            b.Property(n => n.Delivered).IsConcurrencyToken();
            b.HasIndex(n => new { n.OrderId, n.Version, n.Kind }).IsUnique();
            b.HasIndex(n => n.Due).HasFilter("completed IS NULL");
            b.HasOne<ServiceOrder>().WithMany().HasForeignKey(n => n.OrderId);
        });
        builder.ApplyConfigurationsFromAssembly(typeof(NexoDbContext).Assembly);
        IdentityTables.Configure(builder);
        builder.HasSequence<long>("support_ticket_number");
        builder.HasPostgresExtension("pg_trgm");

        foreach (var entityType in builder.Model.GetEntityTypes().Where(e => e.BaseType is null).ToList())
        {
            var clr = entityType.ClrType;
            // Los Id (GUID v7) se generan en el dominio: así EF trata como nuevas las entidades hijas agregadas a un agregado.
            if (typeof(Entity).IsAssignableFrom(clr))
                builder.Entity(clr).Property(nameof(Entity.Id)).ValueGeneratedNever();
            if (typeof(ITenantEntity).IsAssignableFrom(clr))
                Apply(nameof(TenantFilter), clr, builder);
            if (typeof(ISoftDeletable).IsAssignableFrom(clr))
                Apply(nameof(SoftDeleteFilter), clr, builder);
        }
    }

    private void Apply(string method, Type clr, ModelBuilder builder) =>
        GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!.MakeGenericMethod(clr).Invoke(this, [builder]);

    private void TenantFilter<T>(ModelBuilder builder) where T : class, ITenantEntity =>
        builder.Entity<T>().HasQueryFilter(QueryFilters.Tenant, (Expression<Func<T, bool>>)(e => BypassTenant || e.CompanyId == CurrentCompanyId));

    private void SoftDeleteFilter<T>(ModelBuilder builder) where T : class, ISoftDeletable =>
        builder.Entity<T>().HasQueryFilter(QueryFilters.SoftDelete, (Expression<Func<T, bool>>)(e => !e.IsDeleted));
}

internal static class IdentityTables
{
    public static void Configure(ModelBuilder builder)
    {
        builder.Entity<AppUser>().ToTable("users");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
    }
}
