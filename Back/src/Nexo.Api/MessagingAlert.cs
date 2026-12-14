using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Identity;

internal sealed class MessagingAlert(ISystemDbContext db, IUserDirectory users, IEmailSender sender,
    ILogger<MessagingAlert> logger)
{
    internal async Task Notify(Guid company, string reason, CancellationToken ct)
    {
        try
        {
            var ids = await db.Memberships.Where(m => m.CompanyId == company && m.Status == MembershipStatus.Active &&
                (m.Role == CompanyRole.CompanyAdmin || m.Role == CompanyRole.CompanyOwner)).Select(m => m.UserId).ToArrayAsync(ct);
            var name = await db.Companies.Where(c => c.Id == company).Select(c => c.Name).SingleAsync(ct);
            foreach (var admin in (await users.GetAsync(ids, ct)).Values)
                await sender.SendAsync(new EmailMessage(admin.Email, name + " · WhatsApp · Revisa la conexión",
                    reason, ["Abre Configuración → WhatsApp para revisar el número vinculado.",
                    "En Actividad puedes abrir WhatsApp y enviar el aviso manualmente."]), ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        { logger.LogWarning("No se pudo entregar la alerta de mensajería de {Company} · {Type}", company, e.GetType().Name); }
    }
}
