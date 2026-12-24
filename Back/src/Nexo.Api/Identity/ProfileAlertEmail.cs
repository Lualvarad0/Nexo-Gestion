using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Identity;
using Nexo.Infrastructure.Identity;
using System.Globalization;

namespace Nexo.Api.Identity;

public sealed class ProfileAlertEmail(UserManager<AppUser> users, ISystemDbContext db, IEmailSender sender,
    IConfiguration configuration, TimeProvider clock, ILogger<ProfileAlertEmail> log)
{
    public async Task Send(Guid company, Guid userId, string eventKey, string subject, string body, string path)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        try
        {
            var user = await users.FindByIdAsync(userId.ToString());
            if (user is not { EmailConfirmed: true, Email: { Length: > 0 } address }) return;
            var preferences = ProfileNotificationEndpoints.Read(user);
            if (!preferences.Channels.TryGetValue(eventKey, out var channel) || !channel.Email) return;
            var alerts = await AlertPreferenceEndpoints.Find(db, userId, timeout.Token);
            if (alerts is { Email: false }) return;
            if (!await db.Memberships.AnyAsync(m => m.UserId == userId && m.CompanyId == company &&
                m.Status == MembershipStatus.Active, timeout.Token)) return;
            var zone = await db.Companies.Where(c => c.Id == company).Select(c => c.TimeZone).SingleOrDefaultAsync(timeout.Token);
            if (zone is null) return;
            if (IsQuiet(preferences, TimeOnly.FromDateTime(
                TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime))) return;
            var root = configuration["App:PublicUrl"]?.TrimEnd('/');
            await sender.SendAsync(new EmailMessage(alerts?.AlertEmail ?? address, subject, subject, [body])
            {
                ActionText = string.IsNullOrWhiteSpace(root) ? null : "Ver en Nexo Gestión",
                ActionUrl = string.IsNullOrWhiteSpace(root) ? null : root + path,
            }, timeout.Token);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            log.LogWarning(ex, "No se pudo procesar el correo del aviso {EventKey}", eventKey);
        }
    }

    internal static bool IsQuiet(ProfileNotificationOptions options, TimeOnly now)
    {
        if (!options.Quiet || !TimeOnly.TryParseExact(options.Start, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
            !TimeOnly.TryParseExact(options.End, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end)) return false;
        return start < end ? now >= start && now < end : now >= start || now < end;
    }
}
