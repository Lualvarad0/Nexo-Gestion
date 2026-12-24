using System.Globalization;
using Hangfire;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nexo.Api.Identity;
using Nexo.Application.Common;
using Nexo.Application.Emails;
using Nexo.Application.Visits;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public sealed class PendingDigest(ISystemDbContext db, IServiceScopeFactory scopes, TimeProvider clock, ILogger<PendingDigest> logger)
{
    internal const string Action = "PendingDigestSent";

    [DisableConcurrentExecution(120)]
    public async Task RunAsync(CancellationToken ct)
    {
        var companies = await db.Companies.AsNoTracking().Where(c => c.Status == CompanyStatus.Active)
            .Select(c => new { c.Id, c.TimeZone }).ToArrayAsync(ct);
        foreach (var company in companies)
        {
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(company.TimeZone, out var zone)) continue;
            var local = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone);
            if (local.Hour < 8) continue;
            var day = local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var recipients = await db.Memberships.AsNoTracking()
                .Where(m => m.CompanyId == company.Id && m.Status == MembershipStatus.Active &&
                    !db.AuditLogs.Any(a => a.CompanyId == company.Id && a.UserId == m.UserId && a.Action == Action && a.EntityId == day))
                .Select(m => m.UserId).ToArrayAsync(ct);
            foreach (var id in recipients)
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<PendingDigestRecipient>().SendAsync(company.Id, id, ct);
                }
                catch (Exception e) when (!ct.IsCancellationRequested)
                {
                    logger.LogWarning("Resumen diario pendiente para {Company} · {Type}", company.Id, e.GetType().Name);
                }
            }
        }
    }

}

public sealed class PendingDigestRecipient(ISystemDbContext db, UserManager<AppUser> users, ITemplateMailer mailer,
    TimeProvider clock, IConfiguration config, PendingPush push, AlertMessageRecipient alertMessages, Nexo.Infrastructure.Services.MailServer server)
{
    private const string Action = PendingDigest.Action;

    public async Task<bool> SendAsync(Guid companyId, Guid userId, CancellationToken ct, bool preview = false)
    {
        var membership = await db.Memberships.AsNoTracking().SingleOrDefaultAsync(m => m.CompanyId == companyId &&
            m.UserId == userId && m.Status == MembershipStatus.Active, ct);
        if (membership == null) return false;
        var user = await users.FindByIdAsync(userId.ToString());
        if (user == null || string.IsNullOrWhiteSpace(user.Email) || await users.IsLockedOutAsync(user)) return false;
        var options = ProfileNotificationEndpoints.Read(user);
        // Quien guardó sus preferencias lo recibe a las 18:00 por los canales que eligió; el resto, como siempre, desde las 8:00.
        var alerts = await AlertPreferenceEndpoints.Find(db, userId, ct);
        var topic = alerts?.ReadTopics()[AlertTopics.Digest];
        var byEmail = alerts is null ? options.Channels.TryGetValue("summary", out var channel) && channel.Email : alerts.Email && topic!.Email;
        var byPush = alerts is { Push: true } && topic!.Push;
        var byWhatsApp = alerts is { WhatsApp: true } && topic!.Email;
        if (!byEmail && !byPush && !byWhatsApp) return false;
        var company = await db.Companies.AsNoTracking().Where(c => c.Id == companyId && c.Status == CompanyStatus.Active)
            .SingleOrDefaultAsync(ct);
        if (company == null || company.Plan?.Includes(PlanModule.Reminders) == false) return false;
        var now = clock.GetUtcNow();
        var local = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(company.TimeZone));
        var time = TimeOnly.FromDateTime(local.DateTime);
        if (time.Hour < (alerts is null ? 8 : 18) || options.Quiet && time.IsBetween(TimeOnly.ParseExact(options.Start, "HH:mm", CultureInfo.InvariantCulture),
            TimeOnly.ParseExact(options.End, "HH:mm", CultureInfo.InvariantCulture))) return false;
        var today = DateOnly.FromDateTime(local.DateTime);
        var key = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (preview && server.Current.Host != "mailpit") return false;
        if (!preview && await db.AuditLogs.AnyAsync(a => a.CompanyId == companyId && a.UserId == userId && a.Action == Action && a.EntityId == key, ct))
            return false;

        var list = await PendingReminders.Read(db, companyId, userId, membership.Role, now, today, _ => true, ct, digest: true);
        if (list.Total == 0) return false;
        var count = list.Total == 1 ? "1 pendiente" : $"{list.Total} pendientes";
        var late = list.Late == 1 ? "1 vencido" : $"{list.Late} vencidos";
        var title = list.Team ? "Pendientes de la empresa" : "Mis pendientes";
        if (byEmail)
        {
            List<EmailDetail> rows = [new("Fecha", $"{today:dd/MM/yyyy}" + (preview ? " · Vista previa QA" : "")), new(title, $"{count} · {late}"),
                .. list.Items.Take(10).Select(i => new EmailDetail(i.Code, $"{i.Title} · {i.Reason}"))];
            await mailer.SendAsync(CompanyEmail.Create(EmailTemplates.Digest, company, alerts?.AlertEmail ?? user.Email, user.FullName,
                config["App:PublicUrl"]!.TrimEnd('/') + "/app/inicio", rows,
                ("fecha", $"{today:dd/MM/yyyy}"), ("pendientes", count), ("vencidos", late)) with
            {
                PropagateFailure = true,
                Note = list.Total > 10 ? "Se muestran los primeros 10. Abre la campana en Nexo para consultar el resto." : null,
            }, ct);
        }
        if (preview) return true;
        if (byPush) await push.NotifyAsync(companyId, user, ct); // Un fallo aquí no debe repetir el correo ya enviado.
        if (byWhatsApp) await alertMessages.WhatsAppAsync(companyId, user, $"*{company.Name}*\n{title}: {count} · {late}\n{config["App:PublicUrl"]!.TrimEnd('/')}/app/inicio", ct);
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Company, AuditCategory.Administrative, companyId, now, userId,
            user.FullName, Action, "Resumen diario enviado", "PendingDigest", key));
        await db.SaveChangesAsync(ct);
        return true;
    }
}
