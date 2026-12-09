using Microsoft.EntityFrameworkCore;
using Nexo.Application.Calendar;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;

namespace Nexo.Application.Visits;

public sealed record FieldBusy(TimeOnly Inicio, TimeOnly Fin, string Cliente);
public sealed record FieldAvailability(IReadOnlyList<FieldBusy> Ocupado, IReadOnlyList<string> HorasLibres);

public sealed partial class FieldVisits
{
    public async Task<Result<FieldAvailability>> Availability(Guid technician, DateOnly date, int duration, CancellationToken ct)
    {
        if (!Active || (!Admin && technician != user.UserId)) return Forbidden;
        if (duration is < 15 or > 480 || date < Today || date > Today.AddYears(1))
            return Error.Validation("visit.availability", "Revisa la fecha y la duración de la visita.");
        if (!await db.Memberships.AnyAsync(m => m.UserId == technician && m.Status == MembershipStatus.Active, ct))
            return Error.Validation("visit.assignee", "Selecciona un técnico activo.");
        var prefs = (await Company(ct)).ReadTechnicalPreferences();
        var calendar = await CalendarShared.ItemsAsync(db, directory, user, date, date, ct);
        var busy = calendar.Where(item => (item.Kind is "Visit" or "Event" or "NationalHoliday") &&
            item.Status is not ("Cancelled" or "Done") &&
            (item.Blocks || item.ResponsibleId == technician || item.Participants.Any(p => p.Id == technician)))
            .Select(item => new FieldBusy(item.AllDay ? TimeOnly.MinValue : item.Start,
                item.AllDay ? TimeOnly.MaxValue : item.End, item.Customer ?? (item.Kind == "Visit" ? "Visita" : "Bloqueo de calendario")))
            .OrderBy(slot => slot.Inicio).ToArray();
        var opening = prefs.OnSiteOpening ?? new TimeOnly(8, 0);
        var closing = prefs.OnSiteClosing ?? new TimeOnly(18, 30);
        var notBefore = date == Today ? TimeOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(-5)).DateTime) : TimeOnly.MinValue;
        return new FieldAvailability(busy, FindFreeSlots(opening, closing, duration, notBefore, busy));
    }

    public static string[] FindFreeSlots(TimeOnly opens, TimeOnly closes, int duration, TimeOnly notBefore, IReadOnlyList<FieldBusy> busy)
    {
        var slots = new List<string>();
        if (duration <= 0 || closes <= opens) return [];
        for (var at = (int)Math.Ceiling(opens.ToTimeSpan().TotalMinutes / 30) * 30; at + duration <= closes.ToTimeSpan().TotalMinutes; at += 30)
        {
            var start = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(at));
            var end = start.AddMinutes(duration);
            if (start < notBefore || busy.Any(slot => start < slot.Fin && end > slot.Inicio)) continue;
            slots.Add(start.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture));
        }
        return slots.ToArray();
    }
}
