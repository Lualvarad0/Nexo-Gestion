using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexo.Domain.Catalog;
using Nexo.Domain.Inventory;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;
using Nexo.Domain.Tools;
using Nexo.Domain.Visits;

namespace Nexo.Infrastructure.Persistence;

// Configuración del rediseño de Inventario (repuestos, insumos y herramientas). Las entidades existentes se completan
// aquí con sus columnas nuevas; EF combina estas configuraciones con las de Configurations.cs.

internal static class Quantities
{
    /// <summary>Cantidades de inventario: decimal(18,3) para insumos fraccionables (0.25 jeringa, 0.08 L).</summary>
    public static PropertyBuilder<decimal> AsQuantity(this PropertyBuilder<decimal> p) => p.HasPrecision(18, 3);
    public static PropertyBuilder<decimal?> AsQuantity(this PropertyBuilder<decimal?> p) => p.HasPrecision(18, 3);
}

internal sealed class ProductInventoryConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.Property(x => x.MinStock).AsQuantity();
        b.Property(x => x.Cost).HasPrecision(14, 4);
        b.Property(x => x.Kind).HasDefaultValue(ItemKind.SaleProduct).HasSentinel(ItemKind.SaleProduct);
        b.Property(x => x.Unit).HasDefaultValue(UnitOfMeasure.Unit).HasSentinel(UnitOfMeasure.Unit);
        b.Property(x => x.IsActive).HasDefaultValue(true).HasSentinel(true);
        b.Property(x => x.Icon).HasMaxLength(40);
        b.HasIndex(x => new { x.CompanyId, x.Kind });
    }
}

internal sealed class LocationInventoryConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> b)
    {
        b.Property(x => x.Vehicle).HasMaxLength(80);
        b.HasIndex(x => new { x.CompanyId, x.ResponsibleUserId });
    }
}

internal sealed class StockLevelQuantityConfiguration : IEntityTypeConfiguration<StockLevel>
{
    public void Configure(EntityTypeBuilder<StockLevel> b)
    {
        b.Property(x => x.Quantity).AsQuantity();
        b.Property(x => x.Reserved).AsQuantity();
    }
}

internal sealed class StockMovementLinkConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> b)
    {
        b.Property(x => x.Quantity).AsQuantity();
        b.Property(x => x.UnitCost).HasPrecision(14, 4);
        b.HasIndex(x => new { x.CompanyId, x.ServiceOrderId });
        b.HasIndex(x => new { x.CompanyId, x.VisitId });
        b.HasOne<ServiceOrder>().WithMany().HasForeignKey(x => x.ServiceOrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Visit>().WithMany().HasForeignKey(x => x.VisitId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InventoryCountLineQuantityConfiguration : IEntityTypeConfiguration<InventoryCountLine>
{
    public void Configure(EntityTypeBuilder<InventoryCountLine> b)
    {
        b.Property(x => x.Expected).AsQuantity();
        b.Property(x => x.Counted).AsQuantity();
    }
}

internal sealed class StockReservationConfiguration : IEntityTypeConfiguration<StockReservation>
{
    public void Configure(EntityTypeBuilder<StockReservation> b)
    {
        b.ToTable("stock_reservations");
        b.Property(x => x.Quantity).AsQuantity();
        b.HasIndex(x => new { x.CompanyId, x.ServiceOrderId, x.Status });
        b.HasIndex(x => new { x.CompanyId, x.ProductId, x.Status });
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ServiceOrder>().WithMany().HasForeignKey(x => x.ServiceOrderId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ServiceRecipeConfiguration : IEntityTypeConfiguration<ServiceRecipe>
{
    public void Configure(EntityTypeBuilder<ServiceRecipe> b)
    {
        b.ToTable("service_recipes");
        b.Property(x => x.ServiceType).HasMaxLength(120);
        b.HasIndex(x => new { x.CompanyId, x.ServiceType }).IsUnique().HasFilter("is_deleted = false");
        b.HasMany(x => x.Lines).WithOne().HasForeignKey("ServiceRecipeId").OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ServiceRecipeLineConfiguration : IEntityTypeConfiguration<ServiceRecipeLine>
{
    public void Configure(EntityTypeBuilder<ServiceRecipeLine> b)
    {
        b.ToTable("service_recipe_lines");
        b.Property(x => x.Quantity).AsQuantity();
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class KitTargetConfiguration : IEntityTypeConfiguration<KitTarget>
{
    public void Configure(EntityTypeBuilder<KitTarget> b)
    {
        b.ToTable("kit_targets");
        b.Property(x => x.IdealQuantity).AsQuantity();
        b.HasIndex(x => new { x.CompanyId, x.LocationId, x.ProductId }).IsUnique();
        b.HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class KitReplenishmentRequestConfiguration : IEntityTypeConfiguration<KitReplenishmentRequest>
{
    public void Configure(EntityTypeBuilder<KitReplenishmentRequest> b)
    {
        b.ToTable("kit_replenishment_requests");
        b.Property(x => x.Lines).HasColumnType("jsonb");
        b.Property(x => x.Note).HasMaxLength(500);
        b.HasIndex(x => new { x.CompanyId, x.Status });
        b.HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class OrderMaterialConfiguration : IEntityTypeConfiguration<OrderMaterial>
{
    public void Configure(EntityTypeBuilder<OrderMaterial> b)
    {
        b.ToTable("order_materials", t => t.HasCheckConstraint("ck_order_materials_owner", "service_order_id IS NOT NULL OR visit_id IS NOT NULL"));
        b.Property(x => x.Quantity).AsQuantity();
        b.Property(x => x.UnitCost).HasPrecision(14, 4);
        b.Property(x => x.UnitPrice).HasPrecision(14, 4);
        b.HasIndex(x => new { x.CompanyId, x.ServiceOrderId });
        b.HasIndex(x => new { x.CompanyId, x.VisitId });
        b.Property(x => x.Confirmed).IsConcurrencyToken();
        b.HasOne<ServiceOrder>().WithMany(x => x.Parts).HasForeignKey(x => x.ServiceOrderId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Visit>().WithMany().HasForeignKey(x => x.VisitId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InventorySettingsConfiguration : IEntityTypeConfiguration<InventorySettings>
{
    public void Configure(EntityTypeBuilder<InventorySettings> b)
    {
        b.ToTable("inventory_settings");
        b.HasIndex(x => x.CompanyId).IsUnique();
    }
}

internal sealed class ToolInventoryConfiguration : IEntityTypeConfiguration<Tool>
{
    public void Configure(EntityTypeBuilder<Tool> b)
    {
        b.Property(x => x.RetiredReason).HasMaxLength(500);
        b.HasMany(x => x.Loans).WithOne().HasForeignKey("ToolId").OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ToolLoanConfiguration : IEntityTypeConfiguration<ToolLoan>
{
    public void Configure(EntityTypeBuilder<ToolLoan> b)
    {
        b.ToTable("tool_loans");
        b.Property(x => x.ReturnCondition).HasMaxLength(80);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.HasIndex(x => new { x.CompanyId, x.UserId });
    }
}

internal sealed class ServiceOrderInventoryConfiguration : IEntityTypeConfiguration<ServiceOrder>
{
    public void Configure(EntityTypeBuilder<ServiceOrder> b)
    {
        b.Property(x => x.ServiceType).HasMaxLength(120);
        b.Property(x => x.WaitingForPartsNote).HasMaxLength(300);
    }
}
