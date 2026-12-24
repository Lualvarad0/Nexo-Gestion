using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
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
using Nexo.Infrastructure.Identity;

namespace Nexo.Infrastructure.Persistence;

internal sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> b)
    {
        b.Property(x => x.FullName).HasMaxLength(120);
        b.Property(x => x.IdNumber).HasMaxLength(13);
        b.Property(x => x.JobTitle).HasMaxLength(80);
        b.Property(x => x.City).HasMaxLength(80);
        b.Property(x => x.EmailNotifications).HasDefaultValue(true);
    }
}

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> b)
    {
        b.ToTable("companies");
        b.HasIndex(x => x.Slug).IsUnique();
        b.Property(x => x.PlanKey).HasColumnName("plan").HasMaxLength(40);
        b.HasOne(x => x.Plan).WithMany().HasForeignKey(x => x.PlanKey).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(x => x.Plan).AutoInclude();
        b.OwnsOne(x => x.Subscription, s => s.Property(p => p.Reason).HasMaxLength(300));
        b.Property(x => x.IsTest).HasDefaultValue(false);
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.LegalName).HasMaxLength(160);
        b.Property(x => x.Slug).HasMaxLength(60);
        b.Property(x => x.TaxId).HasMaxLength(20);
        b.Property(x => x.Country).HasMaxLength(60);
        b.Property(x => x.ContactName).HasMaxLength(120);
        b.Property(x => x.ContactEmail).HasMaxLength(256);
        b.Property(x => x.City).HasMaxLength(80);
        b.Property(x => x.Phone).HasMaxLength(40);
        b.Property(x => x.Address).HasMaxLength(200);
        b.Property(x => x.LogoContentType).HasMaxLength(40);
        b.Property(x => x.CustomerSource).HasMaxLength(20);
        b.Property(x => x.ProductSource).HasMaxLength(20);
        b.OwnsOne(x => x.ServiceTicket, t =>
        {
            t.Property(p => p.Title).HasMaxLength(120);
            t.Property(p => p.ImportantNotes).HasMaxLength(2000);
            t.Property(p => p.Footer).HasMaxLength(500);
        });
        b.Navigation(x => x.ServiceTicket).IsRequired();
        b.Property(x => x.StatusReason).HasMaxLength(500);
        b.Property(x => x.TimeZone).HasMaxLength(60);
        b.Property(x => x.Currency).HasMaxLength(3);
        b.Property(x => x.LogoInitials).HasMaxLength(4);
        b.Property(x => x.LogoBackground).HasMaxLength(9);
        b.Property(x => x.PrimaryColor).HasMaxLength(40);
        b.Property(x => x.CardSurchargePercent).HasPrecision(5, 2);
        b.Property(x => x.MetaMensual).HasPrecision(11, 2);
    }
}

internal sealed class PlanConfiguration : IEntityTypeConfiguration<Plan>
{
    public void Configure(EntityTypeBuilder<Plan> b)
    {
        b.ToTable("plans");
        b.HasKey(x => x.Key);
        b.Property(x => x.Key).HasMaxLength(40).ValueGeneratedNever();
        b.HasIndex(x => x.Name).IsUnique();
        b.Property(x => x.Name).HasMaxLength(40);
        b.Property(x => x.Tagline).HasMaxLength(80);
        b.Property(x => x.Color).HasMaxLength(9);
        b.HasData(Plan.Defaults.Select((p, i) => new
        {
            p.Key, Position = i + 1, p.Content.Name, p.Content.Tagline, p.Content.Color, p.Content.MonthlyPrice, p.Content.YearlyPrice, p.Content.MaxUsers,
            p.Content.MaxBranches, p.Content.StorageGb, p.Content.OrdersPerMonth, p.Content.SupportHours, Modules = p.Content.Modules.Select(m => m.ToString()).ToArray(),
        }));
    }
}

internal sealed class PlatformSettingsConfiguration : IEntityTypeConfiguration<PlatformSettings>
{
    public void Configure(EntityTypeBuilder<PlatformSettings> b)
    {
        b.ToTable("platform_settings", t => t.HasCheckConstraint("ck_platform_settings_single", "id = 1"));
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasData(new { Id = PlatformSettings.SingleId, BillingActive = false, GraceUsers = 2, GraceDays = 15 });
    }
}

internal sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> b)
    {
        b.ToTable("branches");
        b.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.Code).HasMaxLength(40);
        b.Property(x => x.City).HasMaxLength(80);
        b.Property(x => x.Address).HasMaxLength(250);
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> b)
    {
        b.ToTable("locations");
        b.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.Code).HasMaxLength(40);
        b.Property(x => x.OperatedBy).HasMaxLength(160);
        b.Property(x => x.OperatorTaxId).HasMaxLength(20);
        b.Property(x => x.OperatorContact).HasMaxLength(160);
        b.Property(x => x.OperatorEmail).HasMaxLength(256);
        b.Property(x => x.Address).HasMaxLength(250);
        b.Property(x => x.Responsible).HasMaxLength(120);
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MembershipConfiguration : IEntityTypeConfiguration<CompanyMembership>
{
    public void Configure(EntityTypeBuilder<CompanyMembership> b)
    {
        b.ToTable("company_memberships");
        b.HasIndex(x => new { x.CompanyId, x.UserId }).IsUnique();
        b.HasIndex(x => x.UserId);
        b.Property(x => x.JobTitle).HasMaxLength(80);
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InvitationConfiguration : IEntityTypeConfiguration<Invitation>
{
    public void Configure(EntityTypeBuilder<Invitation> b)
    {
        b.ToTable("invitations");
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => new { x.Status, x.ExpiresAt });
        b.Property(x => x.Email).HasMaxLength(256);
        b.Property(x => x.FullName).HasMaxLength(120);
        b.Property(x => x.TokenHash).HasMaxLength(64);
        b.Property(x => x.Message).HasMaxLength(1000);
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.ToTable("products");
        b.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique().HasFilter("is_deleted = false");
        b.HasIndex(x => new { x.CompanyId, x.Name });
        b.Property(x => x.Code).HasMaxLength(40);
        b.Property(x => x.Name).HasMaxLength(160);
        b.Property(x => x.Category).HasMaxLength(80);
        b.Property(x => x.Supplier).HasMaxLength(120);
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> b)
    {
        b.ToTable("customers");
        b.HasMany(x => x.SiteAddresses).WithOne().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.CompanyId, x.IdNumber }).IsUnique()
            .HasFilter("is_deleted = false AND id_number NOT IN ('', '9999999999999')");
        b.HasIndex(x => new { x.CompanyId, x.Mobile });
        b.HasMany(x => x.Contacts).WithOne().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.Mobile).HasMaxLength(16);
        b.Property(x => x.PriceList).HasMaxLength(100).HasDefaultValue("General");
        b.Property(x => x.Terms).HasDefaultValue(CustomerTerms.Contado);
        b.Property(x => x.IdentificationType).HasDefaultValue(IdentificationType.Cedula);
        b.Property(x => x.Name).HasMaxLength(160);
        b.Property(x => x.IdNumber).HasMaxLength(40);
        b.Property(x => x.DirectoryNotes).HasMaxLength(4000).HasDefaultValue("").IsConcurrencyToken();
        b.Property<string>("DirectoryName").HasComputedColumnSql(
            "translate(lower(normalize(name)), 'áàâäãåéèêëíìîïóòôöõúùûüñç', 'aaaaaaeeeeiiiiooooouuuunc')", stored: true);
        b.Property<string>("DirectoryPhone").HasComputedColumnSql(
            "regexp_replace(coalesce(phone, ''), '[^0-9]', '', 'g')", stored: true);
        b.HasIndex("DirectoryName").HasMethod("gin").HasOperators("gin_trgm_ops");
        b.HasIndex("DirectoryPhone").HasMethod("gin").HasOperators("gin_trgm_ops");
        b.HasIndex(x => x.IdNumber).HasMethod("gin").HasOperators("gin_trgm_ops");
        b.Property(x => x.City).HasMaxLength(80);
        b.Property(x => x.Address).HasMaxLength(250);
        b.Property(x => x.Phone).HasMaxLength(40);
        b.Property(x => x.Email).HasMaxLength(256);
        b.Property(x => x.ContactName).HasMaxLength(120);
        b.Property(x => x.Relationship).HasMaxLength(60);
        b.HasMany(x => x.Notes).WithOne().HasForeignKey("CustomerId").OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ServiceOrderConfiguration : IEntityTypeConfiguration<ServiceOrder>
{
    public void Configure(EntityTypeBuilder<ServiceOrder> b)
    {
        b.ToTable("service_orders");
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.Status, x.StateSince });
        b.HasIndex(x => x.QuoteToken).IsUnique();
        b.Property(x => x.QuoteDetail).HasMaxLength(2000);
        b.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.SerialNumber });
        b.Property(x => x.AdvanceMethod).HasMaxLength(40);
        b.Property(x => x.Observations).HasMaxLength(1000);
        b.HasIndex(x => new { x.CompanyId, x.TechnicianUserId, x.Status });
        b.HasIndex(x => new { x.CompanyId, x.CustomerId, x.ReceivedAt });
        b.HasIndex(x => new { x.CompanyId, x.CustomerId, x.Status });
        b.Property(x => x.DeviceType).HasMaxLength(60);
        b.Property(x => x.Brand).HasMaxLength(60);
        b.Property(x => x.Model).HasMaxLength(80);
        b.Property(x => x.SerialNumber).HasMaxLength(60);
        b.Property(x => x.Accessories).HasMaxLength(250);
        b.Property(x => x.Condition).HasMaxLength(500);
        b.Property(x => x.ReportedIssue).HasMaxLength(1000);
        b.Property(x => x.Diagnosis).HasMaxLength(2000);
        b.Property(x => x.WorkPerformed).HasMaxLength(2000);
        b.Property(x => x.ReceiverName).HasMaxLength(120);
        b.Property(x => x.ReceiverIdNumber).HasMaxLength(13);
        b.Property(x => x.DeliveryNote).HasMaxLength(500);
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);

        b.HasMany(x => x.Notes).WithOne().HasForeignKey("ServiceOrderId").OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.StatusChanges).WithOne().HasForeignKey("ServiceOrderId").OnDelete(DeleteBehavior.Cascade);

        b.HasMany(x => x.Attachments).WithOne().HasForeignKey("ServiceOrderId").OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Checks).WithOne().HasForeignKey("ServiceOrderId").OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ServiceOrderNoteConfiguration : IEntityTypeConfiguration<ServiceOrderNote>
{
    public void Configure(EntityTypeBuilder<ServiceOrderNote> b)
    {
        b.ToTable("service_order_notes");
        b.HasIndex(n => new { n.CompanyId, n.ExternalId }).IsUnique();
        b.Property(x => x.Text).HasMaxLength(2000);
    }
}

internal sealed class ServiceOrderStatusChangeConfiguration : IEntityTypeConfiguration<ServiceOrderStatusChange>
{
    public void Configure(EntityTypeBuilder<ServiceOrderStatusChange> b) => b.ToTable("service_order_status_changes");
}

internal sealed class ServiceOrderAttachmentConfiguration : IEntityTypeConfiguration<ServiceOrderAttachment>
{
    public void Configure(EntityTypeBuilder<ServiceOrderAttachment> b)
    {
        b.ToTable("service_order_attachments");
        b.Property(x => x.FileName).HasMaxLength(200);
        b.Property(x => x.StorageReference).HasMaxLength(500);
    }
}

internal sealed class ServiceOrderCheckConfiguration : IEntityTypeConfiguration<ServiceOrderCheck>
{
    public void Configure(EntityTypeBuilder<ServiceOrderCheck> b)
    {
        b.ToTable("service_order_checks");
        b.Property(x => x.Key).HasMaxLength(40);
        b.HasIndex("ServiceOrderId", nameof(ServiceOrderCheck.Key)).IsUnique();
    }
}

internal sealed class DeliveryRequirementConfiguration : IEntityTypeConfiguration<DeliveryRequirement>
{
    public void Configure(EntityTypeBuilder<DeliveryRequirement> b)
    {
        b.ToTable("delivery_requirements");
        b.HasIndex(x => new { x.CompanyId, x.Key }).IsUnique().HasFilter("is_deleted = false");
        b.Property(x => x.Key).HasMaxLength(40);
        b.Property(x => x.Title).HasMaxLength(120);
        b.Property(x => x.Description).HasMaxLength(250);
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ToolConfiguration : IEntityTypeConfiguration<Tool>
{
    public void Configure(EntityTypeBuilder<Tool> b)
    {
        b.ToTable("tools");
        b.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique().HasFilter("is_deleted = false");
        b.Property(x => x.Code).HasMaxLength(40);
        b.Property(x => x.Name).HasMaxLength(160);
        b.Property(x => x.Type).HasMaxLength(80);
        b.Property(x => x.Location).HasMaxLength(120);
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.History).WithOne().HasForeignKey("ToolId").OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ToolHistoryConfiguration : IEntityTypeConfiguration<ToolHistoryEntry>
{
    public void Configure(EntityTypeBuilder<ToolHistoryEntry> b)
    {
        b.ToTable("tool_history");
        b.Property(x => x.Description).HasMaxLength(500);
    }
}

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("audit_logs");
        b.HasIndex(x => new { x.Scope, x.OccurredAt });
        b.HasIndex(x => new { x.CompanyId, x.OccurredAt });
        b.Property(x => x.UserName).HasMaxLength(120);
        b.Property(x => x.Action).HasMaxLength(80);
        b.Property(x => x.Description).HasMaxLength(1000);
        b.Property(x => x.EntityType).HasMaxLength(80);
        b.Property(x => x.EntityId).HasMaxLength(64);
        b.Property(x => x.Changes).HasColumnType("jsonb");
        b.Property(x => x.ObjectName).HasMaxLength(200);
        b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.Result).HasMaxLength(60).HasDefaultValue(AuditLog.Ok);
        b.Property(x => x.IpAddress).HasMaxLength(64);
        b.Property(x => x.Device).HasMaxLength(160);
        b.Property(x => x.Automatic).IsRequired();
        b.HasIndex(x => x.GroupId).HasFilter("group_id IS NOT NULL");
        b.HasIndex(x => new { x.Action, x.IpAddress, x.OccurredAt });
    }
}

internal sealed class AuditSealConfiguration : IEntityTypeConfiguration<AuditSeal>
{
    public void Configure(EntityTypeBuilder<AuditSeal> b)
    {
        b.ToTable("audit_seals");
        b.HasKey(x => x.Seq);
        b.Property(x => x.Seq).ValueGeneratedNever();
        b.HasIndex(x => x.AuditId).IsUnique();
        b.Property(x => x.PreviousHash).HasMaxLength(64);
        b.Property(x => x.Hash).HasMaxLength(64);
    }
}

internal sealed class AuditCheckConfiguration : IEntityTypeConfiguration<AuditCheck>
{
    public void Configure(EntityTypeBuilder<AuditCheck> b)
    {
        b.ToTable("audit_checks");
        b.Property(x => x.UserName).HasMaxLength(120);
        b.Property(x => x.AnchorHash).HasMaxLength(64);
        b.Property(x => x.HeadHash).HasMaxLength(64);
        b.Property(x => x.Problem).HasMaxLength(300);
    }
}

internal sealed class UserDashboardLayoutConfiguration : IEntityTypeConfiguration<UserDashboardLayout>
{
    public void Configure(EntityTypeBuilder<UserDashboardLayout> b)
    {
        b.ToTable("user_dashboard_layouts");
        b.HasKey(x => new { x.UserId, x.Panel });
        b.Property(x => x.Panel).HasMaxLength(40);
        b.Property(x => x.Layout).HasColumnType("jsonb");
        b.HasOne<Nexo.Infrastructure.Identity.AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CompanyOnboardingConfiguration : IEntityTypeConfiguration<CompanyOnboarding>
{
    public void Configure(EntityTypeBuilder<CompanyOnboarding> b)
    {
        b.ToTable("company_onboarding");
        b.HasIndex(x => x.CompanyId).IsUnique();
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class BackupDownloadConfiguration : IEntityTypeConfiguration<BackupDownload>
{
    public void Configure(EntityTypeBuilder<BackupDownload> b)
    {
        b.ToTable("backup_downloads");
        b.Property(x => x.TokenHash).HasMaxLength(64);
        b.Property(x => x.FileName).HasMaxLength(120);
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.CompletedAt);
    }
}

internal sealed class PlatformSectionConfiguration : IEntityTypeConfiguration<PlatformSection>
{
    public void Configure(EntityTypeBuilder<PlatformSection> b)
    {
        b.ToTable("platform_sections");
        b.HasKey(x => x.Section);
        b.Property(x => x.Section).HasMaxLength(40);
        b.Property(x => x.Data).HasColumnType("jsonb");
        b.Property(x => x.Secret).HasMaxLength(4000);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.Property(x => x.UpdatedBy).HasMaxLength(200);
    }
}

internal sealed class PlatformAlertConfiguration : IEntityTypeConfiguration<PlatformAlert>
{
    public void Configure(EntityTypeBuilder<PlatformAlert> b)
    {
        b.ToTable("platform_alerts");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Topic).HasMaxLength(40);
        b.Property(x => x.Key).HasMaxLength(200);
        b.Property(x => x.Title).HasMaxLength(200);
        b.Property(x => x.Detail).HasMaxLength(500);
        b.Property(x => x.Path).HasMaxLength(200);
        b.HasIndex(x => new { x.UserId, x.Key }).IsUnique();
        b.HasIndex(x => new { x.UserId, x.CreatedAt });
        b.HasOne<Nexo.Infrastructure.Identity.AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PlatformUserSettingConfiguration : IEntityTypeConfiguration<PlatformUserSetting>
{
    public void Configure(EntityTypeBuilder<PlatformUserSetting> b)
    {
        b.ToTable("platform_user_settings");
        b.HasKey(x => new { x.UserId, x.Section });
        b.Property(x => x.Section).HasMaxLength(40);
        b.Property(x => x.Data).HasColumnType("jsonb");
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasOne<Nexo.Infrastructure.Identity.AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class EmailTemplateVersionConfiguration : IEntityTypeConfiguration<EmailTemplateVersion>
{
    public void Configure(EntityTypeBuilder<EmailTemplateVersion> b)
    {
        b.ToTable("email_template_versions");
        b.HasIndex(x => new { x.Key, x.Version }).IsUnique();
        b.Property(x => x.Key).HasMaxLength(40);
        b.Property(x => x.SenderName).HasMaxLength(80);
        b.Property(x => x.ReplyTo).HasMaxLength(254);
        b.Property(x => x.Subject).HasMaxLength(200);
        b.Property(x => x.Preview).HasMaxLength(250);
        b.Property(x => x.Title).HasMaxLength(200);
        b.Property(x => x.Body).HasMaxLength(4000);
        b.Property(x => x.Button).HasMaxLength(60);
        b.Property(x => x.Footer).HasMaxLength(600);
        b.Property(x => x.AuthorName).HasMaxLength(200);
        b.Property(x => x.Summary).HasMaxLength(300);
        b.HasOne<Nexo.Infrastructure.Identity.AppUser>().WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.SetNull);
        b.HasData(Nexo.Application.Emails.EmailTemplates.All.Select((t, i) => new
        {
            Id = new Guid($"e3a11000-0000-4000-8000-{t.SeedId ?? i + 1:D12}"), t.Key, Version = 1, t.Original.SenderName, t.Original.ReplyTo, t.Original.Subject,
            t.Original.Preview, t.Original.Title, t.Original.Body, t.Original.Button, Details = t.Original.Details.ToArray(), t.Original.LifetimeDays,
            t.Original.RemindAfterThreeDays, t.Original.RemindBeforeExpiry, t.Original.NotifyExpiry, t.Original.Footer,
            AuthorName = "Nexo Gestión", Summary = "Texto original", CreatedAt = new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero),
        }));
    }
}

internal sealed class EmailDeliveryConfiguration : IEntityTypeConfiguration<EmailDelivery>
{
    public void Configure(EntityTypeBuilder<EmailDelivery> b)
    {
        b.ToTable("email_deliveries");
        b.HasIndex(x => new { x.Key, x.SentAt });
        b.Property(x => x.Key).HasMaxLength(40);
        b.HasOne<Invitation>().WithMany().HasForeignKey(x => x.InvitationId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class UserAlertPreferencesConfiguration : IEntityTypeConfiguration<UserAlertPreferences>
{
    public void Configure(EntityTypeBuilder<UserAlertPreferences> b)
    {
        b.ToTable("user_alert_preferences");
        b.HasKey(x => x.UserId);
        b.Property(x => x.UserId).ValueGeneratedNever();
        b.Property(x => x.Topics).HasColumnType("jsonb");
        b.Property(x => x.Sent).HasColumnType("jsonb");
        b.Property(x => x.AlertEmail).HasMaxLength(254);
        b.Property(x => x.PendingEmail).HasMaxLength(254);
        b.Property(x => x.PendingEmailHash).HasMaxLength(64);
        b.HasIndex(x => x.PendingEmailHash).IsUnique();
        b.HasOne<Nexo.Infrastructure.Identity.AppUser>().WithOne().HasForeignKey<UserAlertPreferences>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> b)
    {
        b.ToTable("user_sessions");
        b.HasIndex(x => x.RefreshTokenHash).IsUnique();
        b.HasIndex(x => x.PreviousRefreshTokenHash);
        b.HasIndex(x => x.UserId);
        b.Property(x => x.RefreshTokenHash).HasMaxLength(64);
        b.Property(x => x.PreviousRefreshTokenHash).HasMaxLength(64);
        b.Property(x => x.RevokedReason).HasMaxLength(60);
        b.Property(x => x.UserAgent).HasMaxLength(256);
        b.Property(x => x.IpAddress).HasMaxLength(64);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SupportAccessGrantConfiguration : IEntityTypeConfiguration<SupportAccessGrant>
{
    public void Configure(EntityTypeBuilder<SupportAccessGrant> b)
    {
        b.ToTable("support_access_grants");
        b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.Ticket).HasMaxLength(40);
        b.HasIndex(x => x.PlatformUserId).IsUnique().HasFilter("ended_at IS NULL");
        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.PlatformUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ServerErrorConfiguration : IEntityTypeConfiguration<ServerError>
{
    public void Configure(EntityTypeBuilder<ServerError> b)
    {
        b.ToTable("server_errors");
        b.HasIndex(x => x.OccurredAt);
        b.HasIndex(x => new { x.Endpoint, x.OccurredAt });
        b.Property(x => x.Endpoint).HasMaxLength(300);
        b.Property(x => x.Message).HasMaxLength(1000);
    }
}

internal sealed class StockLevelConfiguration : IEntityTypeConfiguration<StockLevel>
{
    public void Configure(EntityTypeBuilder<StockLevel> b)
    {
        // Sin check de cantidad >= 0: el stock negativo es configurable por empresa (InventorySettings) y lo valida el dominio.
        b.ToTable("stock_levels", t => t.HasCheckConstraint("ck_stock_levels_reserved", "reserved >= 0"));
        b.HasIndex(x => new { x.CompanyId, x.ProductId, x.LocationId }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.LocationId });
        // Concurrencia optimista con xmin: dos ventas simultáneas no pueden dejar el stock negativo.
        b.Property<uint>("Version").IsRowVersion();
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SerialUnitConfiguration : IEntityTypeConfiguration<SerialUnit>
{
    public void Configure(EntityTypeBuilder<SerialUnit> b)
    {
        b.ToTable("serial_units");
        b.Property(x => x.Serial).HasMaxLength(60);
        b.HasIndex(x => new { x.CompanyId, x.ProductId, x.Serial }).IsUnique().HasFilter("status = 'InStock'");
        b.HasIndex(x => new { x.CompanyId, x.Serial });
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> b)
    {
        b.ToTable("stock_movements");
        b.HasIndex(x => new { x.CompanyId, x.At });
        b.HasIndex(x => new { x.CompanyId, x.ProductId, x.At });
        b.Property(x => x.Reason).HasMaxLength(160);
        b.Property(x => x.Reference).HasMaxLength(160);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InventoryCountConfiguration : IEntityTypeConfiguration<InventoryCount>
{
    public void Configure(EntityTypeBuilder<InventoryCount> b)
    {
        b.ToTable("inventory_counts");
        b.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
        b.HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey("InventoryCountId").OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class InventoryCountLineConfiguration : IEntityTypeConfiguration<InventoryCountLine>
{
    public void Configure(EntityTypeBuilder<InventoryCountLine> b)
    {
        b.ToTable("inventory_count_lines");
        b.Property(x => x.Explanation).HasMaxLength(250);
    }
}


internal sealed class CustomerContactConfiguration : IEntityTypeConfiguration<CustomerContact>
{
    public void Configure(EntityTypeBuilder<CustomerContact> b)
    {
        b.ToTable("customer_contacts");
        b.HasIndex(x => new { x.CompanyId, x.CustomerId });
        b.Property(x => x.Name).HasMaxLength(160);
        b.Property(x => x.Mobile).HasMaxLength(16);
        b.Property(x => x.Email).HasMaxLength(256);
    }
}

internal sealed class CustomerAddressConfiguration : IEntityTypeConfiguration<CustomerAddress>
{
    public void Configure(EntityTypeBuilder<CustomerAddress> b)
    {
        b.ToTable("customer_addresses");
        b.HasIndex(x => new { x.CompanyId, x.CustomerId });
        b.HasIndex(x => new { x.CompanyId, x.CustomerId, x.Primary }).IsUnique().HasFilter("\"primary\" = true");
        b.Property(x => x.Alias).HasMaxLength(80);
        b.Property(x => x.City).HasMaxLength(80);
        b.Property(x => x.Address).HasMaxLength(250);
        b.Property(x => x.Reference).HasMaxLength(200);
        b.Property(x => x.ContactName).HasMaxLength(120);
        b.Property(x => x.ContactPhone).HasMaxLength(40);
    }
}

internal sealed class CustomerNoteConfiguration : IEntityTypeConfiguration<CustomerNote>
{
    public void Configure(EntityTypeBuilder<CustomerNote> b)
    {
        b.ToTable("customer_notes");
        b.Property(x => x.Text).HasMaxLength(2000);
    }
}

internal sealed class CustomerRelationshipConfiguration : IEntityTypeConfiguration<CustomerRelationship>
{
    public void Configure(EntityTypeBuilder<CustomerRelationship> b)
    {
        b.ToTable("customer_relationships");
        b.Property(x => x.Name).HasMaxLength(60);
        b.HasIndex(x => new { x.CompanyId, x.Name }).IsUnique().HasFilter("is_deleted = false");
    }
}

internal sealed class FollowUpConfiguration : IEntityTypeConfiguration<FollowUp>
{
    public void Configure(EntityTypeBuilder<FollowUp> b)
    {
        b.ToTable("follow_ups");
        b.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.Status, x.DueOn });
        b.Property(x => x.Description).HasMaxLength(250);
        b.Property(x => x.Origin).HasMaxLength(80);
        b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> b)
    {
        b.ToTable("suppliers");
        b.HasIndex(x => new { x.CompanyId, x.Name }).IsUnique().HasFilter("is_deleted = false");
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.TaxId).HasMaxLength(13);
        b.Property(x => x.ContactName).HasMaxLength(120);
        b.Property(x => x.Email).HasMaxLength(256);
        b.Property(x => x.Phone).HasMaxLength(40);
        b.Property(x => x.PaymentTerms).HasMaxLength(40);
    }
}

internal sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> b)
    {
        b.ToTable("purchase_orders");
        b.HasIndex(x => new { x.CompanyId, x.Year, x.Number }).IsUnique();
        b.Property(x => x.Notes).HasMaxLength(500);
        b.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey("PurchaseOrderId").OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> b)
    {
        b.ToTable("purchase_order_lines");
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ReceptionConfiguration : IEntityTypeConfiguration<Reception>
{
    public void Configure(EntityTypeBuilder<Reception> b)
    {
        b.ToTable("receptions");
        b.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
        b.Property(x => x.Document).HasMaxLength(80);
        b.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey("ReceptionId").OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ReceptionLineConfiguration : IEntityTypeConfiguration<ReceptionLine>
{
    public void Configure(EntityTypeBuilder<ReceptionLine> b) => b.ToTable("reception_lines");
}

internal sealed class CustomerOrderConfiguration : IEntityTypeConfiguration<CustomerOrder>
{
    public void Configure(EntityTypeBuilder<CustomerOrder> b)
    {
        b.ToTable("customer_orders");
        b.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.Status });
        b.Property(x => x.Notes).HasMaxLength(500);
        b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey("CustomerOrderId").OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Payments).WithOne().HasForeignKey("CustomerOrderId").OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CustomerOrderLineConfiguration : IEntityTypeConfiguration<CustomerOrderLine>
{
    public void Configure(EntityTypeBuilder<CustomerOrderLine> b)
    {
        b.ToTable("customer_order_lines");
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OrderPaymentConfiguration : IEntityTypeConfiguration<OrderPayment>
{
    public void Configure(EntityTypeBuilder<OrderPayment> b)
    {
        b.ToTable("order_payments");
        b.Property(x => x.Method).HasMaxLength(40);
    }
}

internal sealed class SaleConfiguration : IEntityTypeConfiguration<Sale>
{
    public void Configure(EntityTypeBuilder<Sale> b)
    {
        b.ToTable("sales");
        b.HasIndex(x => new { x.CompanyId, x.Establishment, x.EmissionPoint, x.Sequence }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.SoldAt });
        b.HasIndex(x => new { x.CompanyId, x.Delivery });
        b.Property(x => x.Establishment).HasMaxLength(3);
        b.Property(x => x.EmissionPoint).HasMaxLength(3);
        b.Property(x => x.PaymentMethod).HasMaxLength(40);
        b.Property(x => x.ReceivedBy).HasMaxLength(120);
        b.Property(x => x.ReceivedById).HasMaxLength(20);
        b.Property(x => x.CustomerResponse).HasMaxLength(500);
        b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CustomerOrder>().WithMany().HasForeignKey(x => x.CustomerOrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey("SaleId").OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Payments).WithOne().HasForeignKey("SaleId").OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Notices).WithOne().HasForeignKey("SaleId").OnDelete(DeleteBehavior.Cascade);
        b.Ignore(x => x.Total);
        b.Ignore(x => x.Paid);
        b.Ignore(x => x.Balance);
        b.Ignore(x => x.Invoice);
    }
}

internal sealed class SaleLineConfiguration : IEntityTypeConfiguration<SaleLine>
{
    public void Configure(EntityTypeBuilder<SaleLine> b)
    {
        b.ToTable("sale_lines");
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.Ignore(x => x.Subtotal);
    }
}

internal sealed class SalePaymentConfiguration : IEntityTypeConfiguration<SalePayment>
{
    public void Configure(EntityTypeBuilder<SalePayment> b)
    {
        b.ToTable("sale_payments");
        b.HasIndex("CompanyId", nameof(SalePayment.At));
        b.Property(x => x.Method).HasMaxLength(40);
    }
}

internal sealed class SaleNoticeConfiguration : IEntityTypeConfiguration<SaleNotice>
{
    public void Configure(EntityTypeBuilder<SaleNotice> b)
    {
        b.ToTable("sale_notices");
        b.Property(x => x.Channel).HasMaxLength(40);
        b.Property(x => x.To).HasMaxLength(120);
        b.Property(x => x.Note).HasMaxLength(600);
    }
}

internal sealed class VisitConfiguration : IEntityTypeConfiguration<Visit>
{
    public void Configure(EntityTypeBuilder<Visit> b)
    {
        b.ToTable("visits");
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.DurationMinutes).HasDefaultValue(60);
        b.Property(x => x.FieldReportJson).HasColumnType("jsonb");
        b.Property(x => x.OnSiteWorkJson).HasColumnType("jsonb");
        b.HasOne<ServiceOrder>().WithMany().HasForeignKey(x => x.ServiceOrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Events).WithOne().HasForeignKey("VisitId").OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.Date });
        b.HasIndex(x => new { x.CompanyId, x.AssignedUserId, x.Status });
        b.Property(x => x.Address).HasMaxLength(200);
        b.Property(x => x.City).HasMaxLength(80);
        b.Property(x => x.Province).HasMaxLength(60);
        b.Property(x => x.Reason).HasMaxLength(300);
        b.Property(x => x.Result).HasMaxLength(1000);
        b.Property(x => x.NextAction).HasMaxLength(300);
        b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Notes).WithOne().HasForeignKey("VisitId").OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Attachments).WithOne().HasForeignKey("VisitId").OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class VisitEventConfiguration : IEntityTypeConfiguration<VisitEvent>
{
    public void Configure(EntityTypeBuilder<VisitEvent> b) => b.ToTable("visit_events");
}

internal sealed class VisitNoteConfiguration : IEntityTypeConfiguration<VisitNote>
{
    public void Configure(EntityTypeBuilder<VisitNote> b)
    {
        b.ToTable("visit_notes");
        b.Property(x => x.Text).HasMaxLength(1000);
    }
}

internal sealed class VisitAttachmentConfiguration : IEntityTypeConfiguration<VisitAttachment>
{
    public void Configure(EntityTypeBuilder<VisitAttachment> b)
    {
        b.ToTable("visit_attachments");
        b.Property(x => x.StorageKey).HasMaxLength(200);
        b.Property(x => x.FileName).HasMaxLength(200);
    }
}

internal sealed class CalendarEventConfiguration : IEntityTypeConfiguration<CalendarEvent>
{
    public void Configure(EntityTypeBuilder<CalendarEvent> b)
    {
        b.ToTable("calendar_events");
        b.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.Date });
        b.Property(x => x.Title).HasMaxLength(160);
        b.Property(x => x.Resource).HasMaxLength(120);
        b.Property(x => x.Platform).HasMaxLength(60);
        b.Property(x => x.Link).HasMaxLength(500);
        b.Property(x => x.PlaceAddress).HasMaxLength(200);
        b.Property(x => x.PlaceCity).HasMaxLength(80);
        b.Property(x => x.PlaceReference).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.CancelReason).HasMaxLength(300);
        b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Participants).WithOne().HasForeignKey("CalendarEventId").OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Guests).WithOne().HasForeignKey("CalendarEventId").OnDelete(DeleteBehavior.Cascade);
        b.Ignore(x => x.Code);
        b.Ignore(x => x.BlocksEveryone);
    }
}

internal sealed class EventParticipantConfiguration : IEntityTypeConfiguration<EventParticipant>
{
    public void Configure(EntityTypeBuilder<EventParticipant> b)
    {
        b.ToTable("event_participants");
        b.HasIndex("CalendarEventId", nameof(EventParticipant.UserId)).IsUnique();
    }
}

internal sealed class EventGuestConfiguration : IEntityTypeConfiguration<EventGuest>
{
    public void Configure(EntityTypeBuilder<EventGuest> b)
    {
        b.ToTable("event_guests");
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.Email).HasMaxLength(256);
    }
}

internal sealed class WorkTeamConfiguration : IEntityTypeConfiguration<WorkTeam>
{
    public void Configure(EntityTypeBuilder<WorkTeam> b)
    {
        b.ToTable("work_teams");
        b.HasIndex(x => new { x.CompanyId, x.Name }).IsUnique().HasFilter("is_deleted = false");
        b.Property(x => x.Name).HasMaxLength(80);
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Members).WithOne().HasForeignKey("WorkTeamId").OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class WorkTeamMemberConfiguration : IEntityTypeConfiguration<WorkTeamMember>
{
    public void Configure(EntityTypeBuilder<WorkTeamMember> b)
    {
        b.ToTable("work_team_members");
        b.HasIndex("WorkTeamId", nameof(WorkTeamMember.UserId)).IsUnique();
    }
}
