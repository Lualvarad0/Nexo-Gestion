using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Service;
using Nexo.Domain.Tools;
using Nexo.Domain.Visits;

namespace Nexo.Application.Visits;

public sealed record PendingItem(string Kind, string Code, string Title, string Reason, bool Overdue,
    DateOnly Date, string Route, Guid? VisitId = null, string? Decision = null, string Version = "")
{
    public string Key => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes($"{Kind}|{Code}|{VisitId}|{Route}|{Reason}|{Date:yyyyMMdd}|{Version}")));
}
public sealed record PendingList(bool Team, int Total, int Late, IReadOnlyList<PendingItem> Items);

public static class PendingReminders
{
    public static async Task<PendingList> Read(IAppDbContext db, Guid company, Guid user, CompanyRole role,
        DateTimeOffset now, DateOnly today, Func<string, bool> enabled, CancellationToken ct, bool digest = false)
    {
        bool Can(Module module) => RolePermissions.Has(role, module, PermissionAction.View);
        var team = role is CompanyRole.CompanyOwner or CompanyRole.CompanyAdmin;
        var items = new List<PendingItem>();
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
                where (team && o.TechnicianUserId == Guid.Empty) || due <= today || o.Status == ServiceOrderStatus.ReadyForDelivery ||
                    (o.Status == ServiceOrderStatus.PendingApproval && o.StateSince <= limit)
                select new { o.Number, o.Id, o.TechnicianUserId, o.StateSince, o.Status, c.Name, Due = due }).ToListAsync(ct);
            foreach (var o in orders)
            {
                var reason = o.Status == ServiceOrderStatus.ReadyForDelivery ? "Listo para entregar" :
                    o.Status == ServiceOrderStatus.PendingApproval ? "Esperando aprobación" : "Entrega prometida";
                if (o.Due < today) reason += $" · vencida el {o.Due:dd/MM}";
                else if (o.Due == today) reason += " · hoy";
                var decision = !team ? null : o.TechnicianUserId == Guid.Empty ? "Asignar técnico" :
                    o.Status == ServiceOrderStatus.PendingApproval && o.StateSince <= limit ? "Contactar al cliente" :
                    o.Due < today ? "Revisar entrega vencida" : null;
                items.Add(new("order", ServiceOrder.FormatCode(o.Number), o.Name, reason, o.Due < today,
                    o.Due ?? today, "/app/servicio/ordenes/" + o.Id, Decision: decision, Version: $"{o.Status}-{o.StateSince:O}"));
            }
        }
        if ((Can(Module.Visits) || Can(Module.Service)) && enabled("visit"))
        {
            var visits = await (from v in db.Visits.AsNoTracking()
                where v.CompanyId == company && (team || v.AssignedUserId == user) && v.Date <= today
                    && v.Status != VisitStatus.Cancelled && v.Status != VisitStatus.Done
                join c in customers on v.CustomerId equals c.Id
                orderby v.Date, v.Time
                select new { v.AssignedUserId, v.Id, v.Number, v.Date, v.Time, v.Status, c.Name }).ToListAsync(ct);
            var next = new HashSet<Guid>();
            foreach (var v in visits)
            {
                if (!digest && v.Date == today && !next.Add(v.AssignedUserId)) continue;
                items.Add(new("visit", $"V-{v.Number:D3}", v.Name,
                    (v.Date < today ? $"Visita vencida · {v.Date:dd/MM}" : "Visita hoy") + $" · {v.Time:HH:mm}",
                    v.Date < today, v.Date, "/app/visitas", v.Id, Version: v.Status.ToString()));
            }
        }
        if (Can(Module.Tools) && enabled("tool"))
        {
            var tools = await db.Tools.AsNoTracking().Where(t => t.CompanyId == company && (team || t.ResponsibleUserId == user)
                && t.DueOn <= today && (t.Status == ToolStatus.Assigned || t.Status == ToolStatus.InField || t.Status == ToolStatus.Overdue))
                .Select(t => new { t.Name, t.Code, t.DueOn }).ToListAsync(ct);
            foreach (var t in tools)
                items.Add(new("tool", t.Code, t.Name, t.DueOn < today ? $"Devolución vencida · {t.DueOn:dd/MM}" : "Devolver hoy",
                    t.DueOn < today, t.DueOn!.Value, "/app/inventario/herramientas"));
        }
        var day = today.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        var since = now.AddHours(-1);
        var hidden = await db.AuditLogs.AsNoTracking().Where(a => a.CompanyId == company && a.UserId == user &&
            a.EntityType == "PendingReminder" && (a.Action == "PendingSeen" + day ||
            (a.Action == "PendingSnooze" && a.OccurredAt > since))).Select(a => a.EntityId).ToListAsync(ct);
        items.RemoveAll(i => hidden.Contains(i.Key));
        return new(team, items.Count, items.Count(x => x.Overdue),
            items.OrderByDescending(x => x.Overdue).ThenBy(x => x.Date).ToArray());
    }
}
