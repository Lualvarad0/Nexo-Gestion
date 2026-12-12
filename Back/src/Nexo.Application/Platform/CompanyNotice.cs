using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;

namespace Nexo.Application.Platform;

public sealed record SendCompanyNotice(Guid[] CompanyIds, string Subject, string Message, string Reason);
public sealed record CompanyNoticeResult(int Sent, IReadOnlyList<Guid> FailedIds);

internal sealed class SendCompanyNoticeHandler(ISystemDbContext db, ICurrentUser user, TimeProvider clock, IEmailSender email,
    ILogger<SendCompanyNoticeHandler> logger) : IHandler<SendCompanyNotice, CompanyNoticeResult>
{
    public async Task<Result<CompanyNoticeResult>> Handle(SendCompanyNotice command, CancellationToken ct)
    {
        var ids = command.CompanyIds?.Distinct().ToArray() ?? [];
        var subject = command.Subject?.Trim();
        var message = command.Message?.Trim();
        var reason = command.Reason?.Trim();
        if (ids.Length is < 1 or > 100 || subject is not { Length: >= 1 and <= 120 } || subject.Any(char.IsControl)
            || message is not { Length: >= 1 and <= 2000 } || reason is not { Length: >= 8 and <= 300 })
            return Error.Validation("company.notice", "Indica destinatarios, asunto, mensaje y motivo válidos.");

        var targets = await db.Companies.AsNoTracking().Where(c => ids.Contains(c.Id)).ToListAsync(ct);
        var failed = new List<Guid>();
        var sent = 0;
        foreach (var id in ids)
        {
            var company = targets.Find(c => c.Id == id);
            if (company is null || company.Status == CompanyStatus.Archived || !new EmailAddressAttribute().IsValid(company.ContactEmail))
            {
                failed.Add(id);
                continue;
            }
            try
            {
                await email.SendAsync(new EmailMessage(company.ContactEmail, subject, subject, [message])
                {
                    PropagateFailure = true,
                }, ct);
                sent++;
                db.Audit(user, clock.GetUtcNow(), AuditCategory.Administrative, company.Id, "company.notice_sent",
                    $"Envió el aviso «{subject}» al propietario. Motivo: {reason}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "No se pudo enviar el aviso a la empresa {CompanyId}", company.Id);
                failed.Add(id);
                db.Audit(user, clock.GetUtcNow(), AuditCategory.Administrative, company.Id, "company.notice_failed",
                    $"Falló el envío del aviso «{subject}» al propietario. Motivo: {reason}");
            }
            await db.SaveChangesAsync(ct);
        }
        return new CompanyNoticeResult(sent, failed);
    }
}
