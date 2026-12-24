using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Identity;

namespace Nexo.Application.Visits;

/// <summary>
/// Avisa al propietario, durante un día, de cada entrada y salida de soporte. Usa la conexión del sistema porque la empresa no
/// tiene permiso para leer los accesos de la plataforma. No depende de las preferencias: es un aviso de seguridad.
/// </summary>
public static class SupportNotices
{
    public static async Task<PendingList> AddAsync(PendingList list, ISystemDbContext db, Guid company, Guid user, CompanyRole role,
        DateTimeOffset now, TimeZoneInfo zone, CancellationToken ct)
    {
        if (role != CompanyRole.CompanyOwner) return list;
        var since = now.AddDays(-1);
        var grants = await db.SupportGrants.AsNoTracking().Where(g => g.CompanyId == company &&
            (g.StartedAt > since || g.EndedAt > since || (g.EndedAt == null && g.ExpiresAt > since))).OrderByDescending(g => g.StartedAt).Take(10).ToListAsync(ct);
        if (grants.Count == 0) return list;

        var items = new List<PendingItem>();
        foreach (var grant in grants)
        {
            var finished = !grant.IsActive(now);
            var at = finished ? grant.EndedAt ?? grant.ExpiresAt : grant.StartedAt;
            var local = TimeZoneInfo.ConvertTime(at, zone);
            var minutes = Math.Max(1, (int)Math.Round((at - grant.StartedAt).TotalMinutes));
            items.Add(new PendingItem("support", "Soporte", finished ? "Soporte salió de tu espacio" : "Soporte entró a tu espacio",
                local.ToString("HH:mm", CultureInfo.InvariantCulture) + (finished ? $" · estuvo {minutes} min" : " · solo lectura") + $" · {grant.Reason}",
                false, DateOnly.FromDateTime(local.DateTime), "/app/soporte", Version: $"{grant.Id}:{finished}"));
        }
        // Un aviso visto no vuelve a salir al día siguiente.
        var hour = now.AddHours(-1);
        var keys = items.Select(i => i.Key).ToList();
        var hidden = await db.AuditLogs.AsNoTracking().Where(a => a.CompanyId == company && a.UserId == user && a.EntityType == "PendingReminder" &&
            a.EntityId != null && keys.Contains(a.EntityId) && (a.Action.StartsWith("PendingSeen") || (a.Action == "PendingSnooze" && a.OccurredAt > hour)))
            .Select(a => a.EntityId).ToListAsync(ct);
        items.RemoveAll(i => hidden.Contains(i.Key));
        return list with { Total = list.Total + items.Count, Items = [.. items, .. list.Items] };
    }
}
