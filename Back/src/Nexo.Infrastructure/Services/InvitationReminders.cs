using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexo.Application.Common;
using Nexo.Application.Emails;
using Nexo.Application.Identity;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Identity;

namespace Nexo.Infrastructure.Services;

/// <summary>
/// Recuerda activar la cuenta a los 3 días y un día antes de que venza el enlace, según lo que diga la plantilla de esa invitación. Del enlace original solo se guarda el hash, así que
/// cada recordatorio lleva uno propio para la misma invitación: vencen, se usan y se anulan juntos.
/// </summary>
public sealed partial class InvitationRemindersJob(ISystemDbContext db, ISecureTokens tokens, ITemplateMailer mailer, IAppLinks links, IUserDirectory directory,
    TimeProvider clock, ILogger<InvitationRemindersJob> logger)
{
    public const string Id = "invitation-reminders";

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (now.ToOffset(TimeSpan.FromHours(-5)).Hour is < 8 or >= 20) return 0;
        var pending = await db.Invitations.Where(i => i.Status == InvitationStatus.Pending && i.ExpiresAt > now).ToListAsync(cancellationToken);
        var owners = await mailer.CurrentAsync(EmailTemplates.Invitation, cancellationToken);
        var members = await mailer.CurrentAsync(EmailTemplates.Member, cancellationToken);
        var sent = 0;
        foreach (var invitation in pending)
        {
            var template = invitation.Kind == InvitationKind.Owner ? owners : members;
            if (invitation.DueReminder(now, template.RemindAfterThreeDays, template.RemindBeforeExpiry) is not { } reminder) continue;
            var company = await db.Companies.FirstAsync(c => c.Id == invitation.CompanyId, cancellationToken);
            if (company.Status is not (CompanyStatus.Active or CompanyStatus.Pending)) continue;
            try
            {
                var (token, hash) = tokens.Generate();
                invitation.AddReminderLink(hash);
                await db.SaveChangesAsync(cancellationToken);
                await mailer.SendAsync(await MessageAsync(company, invitation, token, cancellationToken) with { PropagateFailure = true }, cancellationToken);
                invitation.MarkReminded(reminder, now);
                db.AuditLogs.Add(AuditLog.Create(AuditScope.Company, AuditCategory.Security, company.Id, now, null, "Nexo Gestión", "invitation.reminded",
                    $"Se recordó a {invitation.Email} que active su cuenta.", "Invitation", invitation.Id.ToString(),
                    detail: new AuditDetail { Object = invitation.Email, Reason = reminder == InvitationReminder.ExpiresSoon ? "El enlace vence en menos de un día" : "Tres días sin activar" }));
                await db.SaveChangesAsync(cancellationToken);
                sent++;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                LogFailed(ex, invitation.Id);
            }
        }
        return sent;
    }

    private async Task<TemplateMail> MessageAsync(Company company, Invitation invitation, string token, CancellationToken ct)
    {
        TemplateMail message;
        if (invitation.Kind == InvitationKind.Owner) message = InvitationEmail.Owner(company, invitation, token, links);
        else
        {
            var branches = await db.Branches.Where(b => invitation.BranchIds.Contains(b.Id)).Select(b => b.Name).ToListAsync(ct);
            message = InvitationEmail.Member(company, invitation, token, links, await InvitationNames.InviterAsync(invitation, directory, ct), branches);
        }
        return message with { Key = EmailTemplates.Reminder };
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo enviar el recordatorio de la invitación {Invitation}")]
    private partial void LogFailed(Exception ex, Guid invitation);
}
