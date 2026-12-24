using System.Globalization;
using Hangfire;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nexo.Api.Identity;
using Nexo.Application.Common;
using Nexo.Application.Visits;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

/// <summary>Cada hora agrupa los avisos nuevos de cada persona en un solo correo (y WhatsApp). Solo para quien guardó sus preferencias.</summary>
public sealed class AlertMessages(ISystemDbContext db, IServiceScopeFactory scopes, ILogger<AlertMessages> logger)
{
    public const string Id = "company.alerts";

    [DisableConcurrentExecution(120)]
    public async Task RunAsync(CancellationToken ct)
    {
        var people = await (from p in AlertPreferenceEndpoints.Rows(db).AsNoTracking()
            join m in db.Memberships on p.UserId equals m.UserId
            join c in db.Companies on m.CompanyId equals c.Id
            where m.Status == MembershipStatus.Active && c.Status == CompanyStatus.Active
            select new { p.UserId, m.CompanyId }).ToListAsync(ct);
        foreach (var person in people)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<AlertMessageRecipient>().SendAsync(person.CompanyId, person.UserId, ct);
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Avisos pendientes para {Company} · {Type}", person.CompanyId, e.GetType().Name);
            }
        }
    }
}

public sealed class AlertMessageRecipient(ISystemDbContext db, UserManager<AppUser> users, IEmailSender sender, IServiceProvider services, TimeProvider clock,
    IConfiguration config, ILogger<AlertMessageRecipient> logger)
{
    public async Task<bool> SendAsync(Guid companyId, Guid userId, CancellationToken ct)
    {
        var preferences = await AlertPreferenceEndpoints.Find(db, userId, ct);
        var membership = await db.Memberships.AsNoTracking().SingleOrDefaultAsync(m => m.CompanyId == companyId && m.UserId == userId && m.Status == MembershipStatus.Active, ct);
        if (preferences is null || membership is null || await users.FindByIdAsync(userId.ToString()) is not { Email: { Length: > 0 } login } user ||
            await users.IsLockedOutAsync(user)) return false;
        var company = await db.Companies.AsNoTracking().Where(c => c.Id == companyId && c.Status == CompanyStatus.Active).SingleOrDefaultAsync(ct);
        if (company is null || company.Plan?.Includes(PlanModule.Reminders) == false) return false;
        var now = clock.GetUtcNow();
        var local = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(company.TimeZone));
        if (local.Hour is < 8 or > 20 || ProfileAlertEmail.IsQuiet(ProfileNotificationEndpoints.Read(user), TimeOnly.FromDateTime(local.DateTime))) return false;

        var topics = preferences.ReadTopics();
        var today = DateOnly.FromDateTime(local.DateTime);
        var list = await PendingReminders.Read(db, companyId, userId, membership.Role, now, today, _ => true, ct);
        var active = list.Items.Where(i => AlertRules.Topic(i) is { } topic && topics[topic].Email && AlertRules.Notable(i)).ToArray();
        // La lista de productos cambia con cada venta: el stock se avisa una vez al día.
        string Key(PendingItem item) => item.Kind == "stock" ? "stock-" + today.ToString("yyyyMMdd", CultureInfo.InvariantCulture) : item.Key;
        var sent = preferences.SentTo(companyId);
        var fresh = active.Where(i => !sent.Contains(Key(i))).ToArray();
        var mail = fresh.Where(i => preferences.Email || AlertRules.Topic(i) == AlertTopics.Billing).ToArray();
        var url = config["App:PublicUrl"]!.TrimEnd('/') + "/app/inicio";
        if (mail.Length > 0)
        {
            var title = mail.Length == 1 ? "Tienes un aviso nuevo" : $"Tienes {mail.Length} avisos nuevos";
            await sender.SendAsync(new EmailMessage(preferences.AlertEmail ?? login, $"{title} · {company.Name}", title, [company.Name])
            {
                PropagateFailure = true, Greeting = $"Hola, {user.FullName}",
                Details = mail.Take(10).Select(i => new EmailDetail(i.Code, $"{i.Title} · {i.Reason}")).ToArray(),
                Note = (mail.Length > 10 ? "Se muestran los primeros 10. " : "") + "Elige qué te llega por correo en Mi perfil → Notificaciones.",
                ActionUrl = url, ActionText = "Abrir Nexo",
            }, ct);
        }
        if (preferences.WhatsApp && fresh.Length > 0)
            await WhatsAppAsync(companyId, user, $"*{company.Name}*\n" + string.Join('\n', fresh.Take(10).Select(i => $"• {i.Code} · {i.Title} · {i.Reason}")) + "\n" + url, ct);
        var keys = active.Select(Key).Distinct().ToArray();
        if (!keys.SequenceEqual(sent))
        {
            preferences.MarkSent(companyId, keys);
            await db.SaveChangesAsync(ct);
        }
        return mail.Length > 0;
    }

    /// <summary>Solo a un celular verificado y con el número que conectó la empresa.</summary>
    public async Task WhatsAppAsync(Guid company, AppUser user, string text, CancellationToken ct)
    {
        if (!user.PhoneNumberConfirmed || OrderChannels.Phone(user.PhoneNumber) is not { } number) return;
        try
        {
            var evolution = services.GetRequiredService<Evolution>();
            if ((await evolution.State(company, "state", ct)).Connected)
                await evolution.Request(HttpMethod.Post, "message/sendText/" + Evolution.Name(company), new { number, text, linkPreview = false }, ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("No se pudo enviar el aviso por WhatsApp de {Company} · {Type}", company, e.GetType().Name);
        }
    }
}
