using System.Globalization;
using Hangfire;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Emails;
using Nexo.Application.Platform;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Identity;
using Nexo.Infrastructure.Persistence;
using Nexo.Infrastructure.Services;
using Topics = Nexo.Application.Platform.PlatformAlertSettings;

namespace Nexo.Api.Modules.PlatformSettings;

/// <summary>Reparte los avisos de la plataforma según lo que eligió cada superadministrador en «Mis avisos». Corre cada 5 minutos.</summary>
public sealed class PlatformAlerts(ISystemDbContext system, UserManager<AppUser> users, ITemplateMailer templates, IEmailSender mailer, IAppLinks links,
    PendingPush push, TimeProvider clock, ILogger<PlatformAlerts> logger)
{
    public const string Id = "platform.alerts";
    private static readonly TimeSpan Ecuador = TimeSpan.FromHours(-5);
    private readonly NexoDbContext db = (NexoDbContext)system;

    private sealed record Event(string Topic, string Key, string Title, string Detail, string Path);

    [DisableConcurrentExecution(240)]
    public async Task RunAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var admins = await db.Users.AsNoTracking().Where(u => u.IsPlatformAdmin && (u.LockoutEnd == null || u.LockoutEnd < AppUser.DisabledUntil)).Select(u => u.Id).ToListAsync(ct);
        if (admins.Count == 0) return;
        var events = await ReadAsync(now, ct);
        foreach (var admin in admins)
        {
            var settings = await PersonalSettings.ReadAsync<PlatformAlertSettings>(db, admin, ct);
            var keys = events.Select(e => e.Key).ToList();
            var known = (await db.PlatformAlerts.Where(a => a.UserId == admin && keys.Contains(a.Key)).Select(a => a.Key).ToListAsync(ct)).ToHashSet();
            foreach (var item in events.Where(e => !known.Contains(e.Key)))
            {
                var channels = settings.For(item.Topic);
                if (channels is { App: false, Push: false, Email: false }) continue;
                db.PlatformAlerts.Add(PlatformAlert.Create(admin, item.Topic, item.Key, item.Title, item.Detail, item.Path, channels.App, channels.Push, channels.Email, now));
            }
            await db.SaveChangesAsync(ct);
            await DeliverAsync(admin, settings.Quiet, now, ct);
        }
        await db.PlatformAlerts.Where(a => a.CreatedAt < now.AddDays(-90)).ExecuteDeleteAsync(ct);
    }

    private async Task DeliverAsync(Guid admin, bool quiet, DateTimeOffset now, CancellationToken ct)
    {
        var since = now.AddDays(-1);
        var pending = await db.PlatformAlerts.Where(a => a.UserId == admin && a.CreatedAt >= since && (a.PushPending || a.EmailPending)).OrderBy(a => a.CreatedAt).ToListAsync(ct);
        if (pending.Count == 0 || await users.FindByIdAsync(admin.ToString()) is not { } user) return;
        var silent = quiet && now.ToOffset(Ecuador).Hour is >= 22 or < 7;
        var toPush = pending.Where(a => a.PushPending && (!silent || a.Topic == Topics.Service)).ToList();
        if (toPush.Count > 0)
        {
            // El navegador muestra un texto fijo: un solo aviso basta para todos. Sin dispositivo registrado no hay nada que reintentar.
            await push.NotifyPlatformAsync(user, ct);
            toPush.ForEach(a => a.Pushed());
        }
        foreach (var alert in pending.Where(a => a.EmailPending && user.Email is not null))
        {
            try
            {
                await mailer.SendAsync(new(user.Email!, alert.Title, alert.Title, [alert.Detail])
                {
                    Preheader = alert.Detail, Greeting = $"Hola, {user.FullName}:", ActionText = "Abrir en Nexo", ActionUrl = links.Page(alert.Path),
                    Footnote = "Puedes cambiar qué avisos recibes en Configuración, Mis avisos.", PropagateFailure = true,
                }, ct);
                alert.Emailed();
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Aviso de plataforma por correo pendiente ({Type})", ex.GetType().Name);
                break; // El servidor de correo no responde: se reintenta en la próxima pasada.
            }
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task<List<Event>> ReadAsync(DateTimeOffset now, CancellationToken ct)
    {
        var since = now.AddDays(-1);
        var events = new List<Event>();

        var samples = await db.Set<SystemHealthSnapshot>().AsNoTracking().Where(s => s.At >= since).OrderByDescending(s => s.At).ToListAsync(ct);
        foreach (var service in samples.Where(s => HealthMonitor.Names.ContainsKey(s.Service)).GroupBy(s => s.Service))
        {
            // Dos muestras seguidas: un tropiezo de unos segundos no despierta a nadie.
            var down = service.TakeWhile(s => s.State == "Caído").ToList();
            if (down.Count >= 2 && now - down[0].At < TimeSpan.FromMinutes(15))
                events.Add(new(Topics.Service, $"service:{service.Key}:{down[^1].At:yyyyMMddHHmm}", $"{HealthMonitor.Names[service.Key]} no responde",
                    $"Sin respuesta desde las {down[^1].At.ToOffset(Ecuador):HH:mm}.", "/plataforma/estado"));
        }

        if (await db.AuditChecks.AsNoTracking().OrderByDescending(c => c.Id).FirstOrDefaultAsync(ct) is { Problem: { } problem } check)
            events.Add(new(Topics.Audit, $"audit:{check.BrokenAuditId?.ToString() ?? check.CheckedAt.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}", "La Auditoría fue alterada", problem, "/plataforma/historial"));

        var logs = await db.AuditLogs.AsNoTracking().Where(a => a.OccurredAt >= since && (a.Action == "backup.failed" || a.Action == "login.blocked"))
            .OrderByDescending(a => a.OccurredAt).Take(50).Select(a => new { a.Id, a.Action, a.Description }).ToListAsync(ct);
        events.AddRange(logs.Select(a => a.Action == "backup.failed" ? new Event(Topics.Backup, $"backup:{a.Id}", "Falló la copia de seguridad", a.Description, "/plataforma/configuracion/copias")
            : new Event(Topics.Logins, $"login:{a.Id}", "Intentos fallidos de inicio de sesión", a.Description, "/plataforma/historial")));
        var lastBackup = await db.AuditLogs.AsNoTracking().Where(a => a.Action == "backup.created").MaxAsync(a => (DateTimeOffset?)a.OccurredAt, ct);
        if (lastBackup is { } copy && now - copy > TimeSpan.FromHours(26))
            events.Add(new(Topics.Backup, $"backup-missing:{copy:yyyyMMddHH}", "No se hizo la copia de seguridad",
                $"La última copia es del {copy.ToOffset(Ecuador):dd/MM/yyyy HH:mm}.", "/plataforma/configuracion/copias"));

        var invitations = await (from i in db.Invitations.IgnoreQueryFilters().AsNoTracking()
                                 join c in db.Companies.AsNoTracking() on i.CompanyId equals c.Id
                                 where !c.IsTest && c.Status != CompanyStatus.Archived && i.Kind == InvitationKind.Owner &&
                                       (i.Status == InvitationStatus.Accepted && i.AcceptedAt >= since ||
                                        (i.Status == InvitationStatus.Expired || i.Status == InvitationStatus.Pending) && i.ExpiresAt >= since && i.ExpiresAt <= now)
                                 select new { i.Id, i.Status, i.FullName, Company = c.Name, CompanyId = c.Id }).ToListAsync(ct);
        events.AddRange(invitations.Select(i => i.Status == InvitationStatus.Accepted
            ? new Event(Topics.Activated, $"activated:{i.Id}", $"{i.Company} activó su cuenta", $"{i.FullName} ya puede entrar.", $"/plataforma/empresas/{i.CompanyId}")
            : new Event(Topics.Invitation, $"invitation:{i.Id}", $"Venció la invitación de {i.Company}", $"{i.FullName} no llegó a activar su cuenta.", $"/plataforma/empresas/{i.CompanyId}")));

        var attention = await PlatformAttentionEndpoints.ReadAsync(system, templates, clock, ct);
        var month = now.ToOffset(Ecuador).ToString("yyyyMM", CultureInfo.InvariantCulture);
        events.AddRange(attention.Where(a => a.Type == "support").Select(a => new Event(Topics.Ticket, $"ticket:{a.TargetId}:{now.ToOffset(Ecuador):yyyyMMdd}", a.Title, a.Detail, "/admin/soporte")));
        events.AddRange(attention.Where(a => a.Type == "capacity").Select(a => new Event(Topics.Capacity, $"capacity:{a.TargetId}:{month}", $"{a.Title} está al límite de su plan", a.Detail, $"/plataforma/empresas/{a.TargetId}")));

        var local = now.ToOffset(Ecuador);
        if (local.Hour >= 8)
        {
            var tickets = attention.Count(a => a.Type == "support");
            var expired = attention.Where(a => a.Type == "invitations").Sum(a => a.Count);
            var errors = attention.Where(a => a.Type == "server-error").Sum(a => a.Count);
            events.Add(new(Topics.Digest, $"digest:{local:yyyyMMdd}", $"Resumen de Nexo · {local:dd/MM/yyyy}",
                $"Tickets sin respuesta por más de 24 h: {tickets}. Invitaciones vencidas: {expired}. Errores del servidor en 24 h: {errors}. Empresas al límite: {attention.Count(a => a.Type == "capacity")}.",
                "/plataforma/panel"));
        }
        return events;
    }

    public static void Map(RouteGroupBuilder platform)
    {
        var g = platform.MapGroup("/alerts");
        g.MapGet("", async (NexoSystem system, CancellationToken ct) =>
        {
            var id = system.User.UserId;
            var mine = system.Db.PlatformAlerts.AsNoTracking().Where(a => a.UserId == id && a.InApp);
            return Results.Ok(new
            {
                Unread = await mine.CountAsync(a => a.ReadAt == null, ct),
                Items = await mine.OrderByDescending(a => a.CreatedAt).Take(15).Select(a => new { a.Id, a.Topic, a.Title, a.Detail, a.Path, a.CreatedAt, Read = a.ReadAt != null }).ToListAsync(ct),
            });
        });
        g.MapPost("/read", async (NexoSystem system, CancellationToken ct) =>
        {
            var (id, now) = (system.User.UserId, system.Clock.GetUtcNow());
            await system.Db.PlatformAlerts.Where(a => a.UserId == id && a.ReadAt == null).ExecuteUpdateAsync(s => s.SetProperty(a => a.ReadAt, now), ct);
            return Results.NoContent();
        });
    }
}
