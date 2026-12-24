using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexo.Domain.Support;

namespace Nexo.Infrastructure.Persistence;

internal sealed class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> b)
    {
        b.ToTable("support_tickets");
        b.Property(x => x.Numero).HasDefaultValueSql("nextval('support_ticket_number')");
        b.HasIndex(x => x.Numero).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.UsuarioId, x.ActualizadoEn });
        b.HasIndex(x => new { x.Estado, x.ResueltoEn });
        b.Property(x => x.Modulo).HasMaxLength(80);
        b.Property(x => x.Asunto).HasMaxLength(180);
        b.Property(x => x.DatosTecnicos).HasColumnType("jsonb");
        b.Property(x => x.ComentarioCalificacion).HasMaxLength(1000);
        b.Property(x => x.Revision).IsConcurrencyToken();
    }
}

internal sealed class TicketMessageConfiguration : IEntityTypeConfiguration<TicketMensaje>
{
    public void Configure(EntityTypeBuilder<TicketMensaje> b)
    {
        b.ToTable("support_messages");
        b.HasOne<Ticket>().WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.CompanyId, x.TicketId, x.CreadoEn, x.Id });
        b.Property(x => x.Contenido).HasMaxLength(8000);
    }
}

internal sealed class TicketAttachmentConfiguration : IEntityTypeConfiguration<TicketAdjunto>
{
    public void Configure(EntityTypeBuilder<TicketAdjunto> b)
    {
        b.ToTable("support_attachments");
        b.HasOne<TicketMensaje>().WithMany().HasForeignKey(x => x.MensajeId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.NombreArchivo).HasMaxLength(180);
        b.Property(x => x.TipoMime).HasMaxLength(48);
        b.Property(x => x.StorageKey).HasMaxLength(200);
    }
}

internal sealed class TicketEventConfiguration : IEntityTypeConfiguration<TicketEvento>
{
    public void Configure(EntityTypeBuilder<TicketEvento> b)
    {
        b.ToTable("support_events");
        b.HasOne<Ticket>().WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.CompanyId, x.TicketId, x.CreadoEn, x.Id });
        b.Property(x => x.ValorAnterior).HasMaxLength(200);
        b.Property(x => x.ValorNuevo).HasMaxLength(200);
    }
}

