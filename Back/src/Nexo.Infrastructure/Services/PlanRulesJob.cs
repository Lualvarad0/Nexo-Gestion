using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexo.Application.Common;
using Nexo.Application.Emails;
using Nexo.Application.Platform;
using Nexo.Application.Team;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;

namespace Nexo.Infrastructure.Services;

/// <summary>
/// Cada hora aplica lo que el plan promete sin que nadie lo pida: empieza la gracia de quien ya pasó su límite y cumple la regla
/// elegida para cuando termina una cortesía o una prueba. También pone a regir los precios anunciados.
/// </summary>
public sealed partial class PlanRulesJob(ISystemDbContext db, IInvitationQuotaLock quotaLock, ITemplateMailer mailer, IAppLinks links, ICompanyModuleCache cache,
    TimeProvider clock, ILogger<PlanRulesJob> logger)
{
    public const string Id = "plan-rules";

    public async Task RunAsync(CancellationToken ct)
    {
        foreach (var plan in await db.Plans.Where(p => p.NextPriceAt != null).ToListAsync(ct)) plan.ApplyAnnouncedPrice(clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        var ids = await db.Companies.AsNoTracking().Where(c => c.Status == CompanyStatus.Active && c.PlanKey != null).Select(c => c.Id).ToListAsync(ct);
        foreach (var id in ids)
        {
            try { await ApplyAsync(id, ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested) { LogFailed(ex, id); }
            finally { ((DbContext)db).ChangeTracker.Clear(); }
        }
    }

    private async Task ApplyAsync(Guid id, CancellationToken ct)
    {
        await using var tx = await quotaLock.AcquireAsync(db, id, ct);
        var company = await db.Companies.FirstAsync(c => c.Id == id, ct);
        var now = clock.GetUtcNow();
        var changed = await EndAsync(company, now, ct);
        var quota = await InvitationQuota.Read(db, company, now, ct);
        if (quota.Used > quota.Limit) company.Subscription?.StartGrace(now);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        if (!changed) return;
        cache.Forget(id);
        await mailer.SendAsync(PlanChanges.Mail(company, links), ct);
    }

    /// <summary>Cumple la regla de «Al terminar». «Avisarme» no cambia nada: el aviso sigue en «Requiere tu atención» hasta que se decida.</summary>
    private async Task<bool> EndAsync(Company company, DateTimeOffset now, CancellationToken ct)
    {
        if (company is not { Status: CompanyStatus.Active, Plan: { } plan, Subscription: { Payment: not PlanPayment.Paid } terms }) return false;
        var today = DateRules.Today(clock);
        var ended = terms.DaysLeft(today) is < 0;
        var billing = await db.PlatformSettings.AsNoTracking().Select(s => s.BillingActive).SingleAsync(ct);
        var what = terms.Payment == PlanPayment.Trial ? "la prueba" : "la cortesía";
        // Sin fecha y con «pasar a pagado»: esperaba a que se activaran los cobros.
        if (terms.AtEnd == PlanEnd.MoveToPaid && billing && (ended || terms.Until is null))
            db.AuditLogs.Add(PlanChanges.Apply(company, plan, Subscription.Paid(today, $"Terminó {what}: pasa a pagado, como se eligió al asignarla", now), now, null, "Nexo Gestión"));
        else if (terms.AtEnd == PlanEnd.MoveToBasic && ended)
        {
            var basic = await db.Plans.FirstAsync(p => p.Key == PlanKeys.Basic, ct);
            var reason = $"Terminó {what}: pasa a {basic.Name}, como se eligió al asignarla";
            // Con los cobros apagados nadie puede quedar pagado: sigue sin costo y pasará a pagado cuando se activen.
            db.AuditLogs.Add(PlanChanges.Apply(company, basic, billing ? Subscription.Paid(today, reason, now)
                : Subscription.Courtesy(today, null, PlanEnd.MoveToPaid, reason, now), now, null, "Nexo Gestión"));
        }
        else return false;
        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudieron aplicar las reglas del plan de {Company}")]
    private partial void LogFailed(Exception ex, Guid company);
}
