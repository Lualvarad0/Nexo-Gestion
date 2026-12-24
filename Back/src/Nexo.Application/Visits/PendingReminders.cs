using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Application.Team;
using Nexo.Domain.Identity;
using Nexo.Domain.Service;
using Nexo.Domain.Tools;
using Nexo.Domain.Visits;

namespace Nexo.Application.Visits;

public sealed record PendingItem(string Kind, string Code, string Title, string Reason, bool Overdue,
    DateOnly Date, string Route, Guid? VisitId = null, string? Decision = null, [property: System.Text.Json.Serialization.JsonIgnore] string Version = "", string? Filter = null, int Units = 1, bool Upcoming = false)
{
    public string Key { get; init; } = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes($"{Kind}|{Code}|{VisitId}|{Route}|{(Decision == null ? Date.ToString("yyyyMMdd") : Decision)}|{Version}")));
}
public sealed record PendingList(bool Team, int Total, int Late, IReadOnlyList<PendingItem> Items);

public static class PendingReminders
{
    public static string Relative(DateOnly date, DateOnly today, TimeOnly? hour = null)
    {
        var days = date.DayNumber - today.DayNumber;
        var label = days switch
        {
            < -1 => $"venció hace {-days} días",
            -1 => "venció ayer",
            0 => "vence hoy",
            1 => "vence mañana",
            _ => $"vence en {days} días"
        };
        return hour.HasValue ? $"{label} {hour:HH:mm}" : label;
    }

    private static string Age(TimeSpan age) => age.Days switch
    {
        > 1 => $"hace {age.Days} días",
        1 => "hace 1 día",
        _ => age.TotalHours < 1 ? "hace menos de una hora" : age.Hours == 1 ? "hace 1 hora" : $"hace {age.Hours} horas"
    };

    public static async Task<PendingList> Read(IAppDbContext db, Guid company, Guid user, CompanyRole role,
        DateTimeOffset now, DateOnly today, Func<string, bool> enabled, CancellationToken ct, bool digest = false)
    {
        bool Can(Module module) => RolePermissions.Has(role, module, PermissionAction.View);
        var team = role is CompanyRole.CompanyOwner or CompanyRole.CompanyAdmin;
        var items = new List<PendingItem>();
        var end = today.AddDays((7 - (int)today.DayOfWeek) % 7);
        if (team && Can(Module.Inventory))
        {
            var low = await db.Products.AsNoTracking().Where(p => p.CompanyId == company &&
                db.StockLevels.Where(s => s.CompanyId == company && s.ProductId == p.Id).Sum(s => s.Quantity) < p.MinStock)
                .OrderBy(p => p.Id).Select(p => p.Id).ToArrayAsync(ct);
            if (low.Length > 0)
                items.Add(new("stock", "Stock", low.Length == 1 ? "1 producto bajo el mínimo" : $"{low.Length} productos bajo el mínimo",
                    "Pedir", false, today, "/app/stock/existencias", Decision: "stock", Version: string.Join(",", low), Filter: "Low"));
        }
        var customers = db.Customers.AsNoTracking().Where(c => c.CompanyId == company);
        if (Can(Module.Service) && enabled("order"))
        {
            var limit = now.AddHours(-24);
            var orders = await (from o in db.ServiceOrders.AsNoTracking()
                where o.CompanyId == company && (team || o.TechnicianUserId == user)
                    && o.CancellationReason == null && o.Status != ServiceOrderStatus.Delivered
                join c in customers on o.CustomerId equals c.Id
                join intake in db.ServiceIntakes.Where(i => i.CompanyId == company) on o.Id equals intake.OrderId into matches
                from i in matches.DefaultIfEmpty()
                let due = i == null ? o.LegacyPromise : (DateOnly?)i.EstimatedDelivery
                where (team && o.TechnicianUserId == Guid.Empty) || due <= end || o.Status == ServiceOrderStatus.ReadyForDelivery ||
                    (o.Status == ServiceOrderStatus.PendingApproval && o.StateSince <= limit)
                select new { o.Number, o.Prefix, o.Id, o.TechnicianUserId, o.StateSince, o.Status, c.Name, Due = due }).ToListAsync(ct);
            if (team)
            {
                foreach (var status in new[] { ServiceOrderStatus.PendingApproval, ServiceOrderStatus.ReadyForDelivery })
                {
                    var quote = status == ServiceOrderStatus.PendingApproval;
                    var group = orders.Where(o => o.Status == status && (!quote || o.StateSince <= limit))
                        .OrderBy(o => o.StateSince).ThenBy(o => o.Id).ToArray();
                    if (group.Length == 0) continue;
                    var title = quote ? group.Length == 1 ? "1 presupuesto sin respuesta" : $"{group.Length} presupuestos sin respuesta"
                        : group.Length == 1 ? "1 equipo sin retirar" : $"{group.Length} equipos sin retirar";
                    items.Add(new("order", quote ? "Presupuestos" : "Entregas", title,
                        (group.Length == 1 ? "" : "El más antiguo · ") + Age(now - group[0].StateSince),
                        false, today, "/app/servicio/ordenes", Decision: status.ToString(), Filter: status.ToString(),
                        Version: string.Join(",", group.Select(o => $"{o.Id}:{o.StateSince:O}")), Units: group.Length));
                    orders.RemoveAll(o => o.Status == status && (!quote || o.StateSince <= limit));
                }
            }
            foreach (var o in orders)
            {
                var reason = o.Status == ServiceOrderStatus.ReadyForDelivery ? "Listo para entregar" :
                    o.Status == ServiceOrderStatus.PendingApproval ? "Esperando aprobación" : "Entrega prometida";
                var due = o.Status == ServiceOrderStatus.ReadyForDelivery ||
                    o.Status == ServiceOrderStatus.PendingApproval && o.StateSince <= limit
                    ? o.Due < today ? o.Due.Value : today : o.Due ?? today;
                reason += " · " + (o.Due == due ? Relative(due, today) : Age(now - o.StateSince));
                var decision = team && o.TechnicianUserId == Guid.Empty ? "Asignar técnico" : null;
                items.Add(new("order", ServiceOrder.FormatCode(o.Number, o.Prefix), o.Name, reason, due < today,
                    due, "/app/servicio/ordenes/" + o.Id, Decision: decision, Version: $"{o.Status}-{o.StateSince:O}", Upcoming: due > today));
            }
        }
        if (team && Can(Module.Team))
        {
            var tenant = await db.Companies.AsNoTracking().SingleAsync(c => c.Id == company, ct);
            var quota = await InvitationQuota.Read(db, tenant, now, ct);
            if (quota.Limit is int cap && cap > 0)
                items.Add(new("plan", "Plan", quota.State switch
                    {
                        LimitState.Grace => "Pasaste el límite de usuarios de tu plan",
                        LimitState.GraceEnded => "Tu plan no admite más usuarios",
                        _ => $"Plan al {Math.Round(quota.Used * 100m / cap)} %",
                    }, $"{quota.Used} de {cap} usuarios",
                    false, today, "/app/configuracion/plan", Decision: "plan", Version: $"{quota.Used}/{cap}/{quota.State}"));
        }
        if ((Can(Module.Visits) || Can(Module.Service)) && enabled("visit"))
        {
            var visits = await (from v in db.Visits.AsNoTracking()
                where v.CompanyId == company && (team || v.AssignedUserId == user) && v.Date <= end
                    && v.Status != VisitStatus.Cancelled && v.Status != VisitStatus.Done
                join c in customers on v.CustomerId equals c.Id
                orderby v.Date, v.Time
                select new { v.AssignedUserId, v.Id, v.Number, v.Date, v.Time, v.Status, c.Name }).ToListAsync(ct);
            var next = new HashSet<Guid>();
            foreach (var v in visits)
            {
                if (!digest && v.Date == today && !next.Add(v.AssignedUserId)) continue;
                items.Add(new("visit", $"V-{v.Number:D3}", v.Name,
                    "Visita · " + Relative(v.Date, today, v.Time),
                    v.Date < today, v.Date, "/app/visitas", v.Id, Version: $"{v.Status}-{v.Time:HHmm}", Upcoming: v.Date > today));
            }
        }
        if (Can(Module.Tools) && enabled("tool"))
        {
            var tools = await db.Tools.AsNoTracking().Where(t => t.CompanyId == company && (team || t.ResponsibleUserId == user)
                && t.DueOn <= end && (t.Status == ToolStatus.Assigned || t.Status == ToolStatus.InField || t.Status == ToolStatus.Overdue))
                .Select(t => new { t.Name, t.Code, t.DueOn }).ToListAsync(ct);
            foreach (var t in tools)
                items.Add(new("tool", t.Code, t.Name, "Devolución · " + Relative(t.DueOn!.Value, today),
                    t.DueOn < today, t.DueOn!.Value, "/app/inventario/herramientas", Upcoming: t.DueOn > today));
        }
        var day = today.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        var since = now.AddHours(-1);
        var hidden = await db.AuditLogs.AsNoTracking().Where(a => a.CompanyId == company && a.UserId == user &&
            a.EntityType == "PendingReminder" && (a.Action == "PendingSeen" + day ||
            (a.Action == "PendingSnooze" && a.OccurredAt > since))).Select(a => a.EntityId).ToListAsync(ct);
        items.RemoveAll(i => hidden.Contains(i.Key));
        return new(team, items.Count, items.Count(x => x.Overdue),
            items.OrderBy(x => x.Decision != null ? 0 : x.Overdue ? 1 : 2).ThenBy(x => x.Decision == null ? x.Date : today).ToArray());
    }
}
