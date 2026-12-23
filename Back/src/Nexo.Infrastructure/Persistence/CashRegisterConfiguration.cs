using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexo.Domain.Platform;
using Nexo.Domain.Sales;

namespace Nexo.Infrastructure.Persistence;

internal sealed class CashRegisterConfiguration : IEntityTypeConfiguration<CashRegister>
{
    public void Configure(EntityTypeBuilder<CashRegister> builder)
    {
        builder.ToTable("cash_registers");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.ExpensesJson).HasColumnType("jsonb");
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.CompanyId, x.BranchId }).IsUnique()
            .HasFilter("closed_at IS NULL AND NOT is_deleted");
    }
}
