using Microsoft.EntityFrameworkCore;
using Nexo.Application.Visits;
using Nexo.Domain.Platform;
using Nexo.Domain.Common;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Nexo.Application.Common;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Identity;

internal sealed record ProfileChannel(bool InApp, bool Email, bool WhatsApp);
internal sealed record ProfileNotificationOptions(Dictionary<string, ProfileChannel> Channels, bool Quiet, string Start, string End);

internal static class ProfileNotificationEndpoints
{
    private static readonly string[] Events =
        ["visit", "order", "quote", "support", "tool", "kit", "summary"];

    public static void MapProfileNotifications(this RouteGroupBuilder group)
    {
        Nexo.Api.Modules.PendingPush.Map(group);
        group.MapGet("/pendientes", async (UserManager<AppUser> users, ICurrentUser current,
            IAppDbContext db, ISystemDbContext system, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            if (current.IsSupportSession || current.Role is not { } role || tenant.CompanyId is not { } company ||
                await Find(users, current) is not { } user) return Results.Forbid();
            var zone = await db.Companies.Where(c => c.Id == company && c.Status == CompanyStatus.Active)
                .Select(c => c.TimeZone).SingleOrDefaultAsync(ct);
            if (zone == null) return Results.Forbid();
            var now = clock.GetUtcNow();
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
            var channels = Read(user).Channels;
            var list = await PendingReminders.Read(db, company, user.Id, role, now, today,
                key => channels.TryGetValue(key, out var channel) && channel.InApp, ct);
            return Results.Ok(await SupportNotices.AddAsync(list, system, company, user.Id, role, now, TimeZoneInfo.FindSystemTimeZoneById(zone), ct));
        });
        group.MapPost("/pendientes/{key}/{actionName}", async (string key, string actionName,
            UserManager<AppUser> users, ICurrentUser current, IAppDbContext db, ISystemDbContext system, ITenantContext tenant,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (current.IsSupportSession || current.Role is not { } role || tenant.CompanyId is not { } company ||
                await Find(users, current) is not { } user) return Results.Forbid();
            if (actionName is not ("visto" or "posponer")) return Results.BadRequest();
            var zone = await db.Companies.Where(c => c.Id == company && c.Status == CompanyStatus.Active)
                .Select(c => c.TimeZone).SingleOrDefaultAsync(ct);
            if (zone == null) return Results.Forbid();
            var now = clock.GetUtcNow();
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
            var channels = Read(user).Channels;
            var list = await PendingReminders.Read(db, company, user.Id, role, now, today,
                k => channels.TryGetValue(k, out var channel) && channel.InApp, ct);
            list = await SupportNotices.AddAsync(list, system, company, user.Id, role, now, TimeZoneInfo.FindSystemTimeZoneById(zone), ct);
            var item = list.Items.SingleOrDefault(i => i.Key == key);
            if (item == null) return Results.NotFound();
            var seen = actionName == "visto";
            db.AuditLogs.Add(AuditLog.Create(AuditScope.Company, AuditCategory.Administrative, company, now, user.Id,
                user.FullName, seen ? "PendingSeen" + today.ToString("yyyyMMdd", CultureInfo.InvariantCulture) : "PendingSnooze",
                item.Code + (seen ? " visto por hoy" : " pospuesto una hora"), "PendingReminder", key));
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        group.MapGet("/notificaciones", async (UserManager<AppUser> users, ICurrentUser current) =>
        {
            var user = await Find(users, current);
            if (user is null) return Results.Unauthorized();
            return Results.Ok(Read(user));
        });
        group.MapPut("/notificaciones", async (ProfileNotificationOptions options, UserManager<AppUser> users, ICurrentUser current) =>
        {
            var user = await Find(users, current);
            if (user is null) return Results.Unauthorized();
            if (options.Channels is null || options.Channels.Count != Events.Length ||
                Events.Any(key => !options.Channels.TryGetValue(key, out var channel) || channel is null) ||
                !TimeOnly.TryParseExact(options.Start, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
                !TimeOnly.TryParseExact(options.End, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) ||
                options.Quiet && start == end)
                return Results.Problem(statusCode: 400, detail: "Revisa los canales y las horas del modo No molestar.");
            user.ProfileNotifications = JsonSerializer.Serialize(options);
            var saved = await users.UpdateAsync(user);
            return saved.Succeeded ? Results.Ok(options) :
                Results.Problem(statusCode: 409, detail: "Tu perfil cambió. Vuelve a cargarlo antes de guardar.");
        });
    }

    internal static ProfileNotificationOptions Read(AppUser user) =>
        (user.ProfileNotifications is { } value ? JsonSerializer.Deserialize<ProfileNotificationOptions>(value) : null)
        ?? Defaults(user.EmailNotifications);

    private static ProfileNotificationOptions Defaults(bool email) => new(
        Events.ToDictionary(key => key, key => new ProfileChannel(key != "summary",
            email && key is "visit" or "order" or "support" or "summary", false)),
        false, "20:00", "07:00");

    private static Task<AppUser?> Find(UserManager<AppUser> users, ICurrentUser current) =>
        current.UserId is { } id ? users.FindByIdAsync(id.ToString()) : Task.FromResult<AppUser?>(null);
}
