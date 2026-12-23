using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Inventory;
using Nexo.Domain.Service;

namespace Nexo.Application.Service;

public sealed record OrderEvent(DateTimeOffset At, string Kind, string Text, string By, bool Visible = false, string? Receipt = null, DateTimeOffset? ReadAt = null, bool Unseen = false, string? Manual = null, DateTimeOffset? TrackingOpenedAt = null, string? ManualPhone = null);

internal static class OrderActivity
{
    public static async Task<OrderEvent[]> Read(IAppDbContext db, ServiceOrder o, Dictionary<Guid, string> names,
        QuoteTotals totals, IReadOnlyList<PartDto> lines, CancellationToken ct)
    {
        var events = new List<OrderEvent>();
        foreach (var change in o.StatusChanges)
        {
            var label = change.Status switch
            {
                ServiceOrderStatus.Received => "Recibido",
                ServiceOrderStatus.Diagnosing => "En diagnóstico",
                ServiceOrderStatus.PendingApproval => "Esperando aprobación",
                ServiceOrderStatus.Repairing => "En reparación",
                ServiceOrderStatus.ReadyForDelivery => "Listo para entregar",
                _ => "Entregado"
            };
            events.Add(new(change.At, "Etapa", label, names.Name(change.ByUserId)));
        }
        var notices = await db.OrderNotices.AsNoTracking().Where(n => n.OrderId == o.Id && n.Completed != null && n.Outcome != null).ToListAsync(ct);
        foreach (var n in notices)
        {
            var sentAt = n.Completed!.Value;
            var opened = o.Notes.Where(x => x.Channel == "Seguimiento" && x.At >= sentAt)
                .Select(x => (DateTimeOffset?)x.At).Min();
            var read = n.ProviderId == null ? null : n.Read;
            var manual = n.Outcome!.Contains("manual") || n.Failed || n.Fallback;
            var status = n.Failed || n.Outcome.Contains("fallido") ? "falló" :
                read != null ? "✓✓ leído" : n.Delivered != null ? "✓✓ entregado" :
                n.Outcome.Contains("enviado") ? "✓ enviado" : "pendiente";
            events.Add(new(sentAt, n.Outcome.Split(" · ")[0], n.EventKind, "", false, status, read,
                read == null && opened == null && DateTimeOffset.UtcNow - sentAt >= TimeSpan.FromHours(24),
                manual && n.Version == o.QuoteToken ? n.Body : null, opened, manual ? n.Destination : null));
        }
        foreach (var note in o.Notes)
        {
            var kind = note.Channel ?? (note.Text is "Recordatorio de retiro enviado por correo." or
                "Recordatorio de aprobación enviado por correo." ? "Correo · enviado" : "Nota");
            events.Add(new(note.At, kind, note.Text, note.ByUserId == Guid.Empty ? "" : names.Name(note.ByUserId), note.VisibleToCustomer));
        }

        foreach (var version in o.Versions())
        {
            events.Add(new(version.SentAt, "Presupuesto", $"Presupuesto #{version.Number} enviado", ""));
            if (version.AnsweredAt is { } answer)
                events.Add(new(answer, "Presupuesto", $"Presupuesto #{version.Number} · {version.State}", ""));
        }

        var movements = await (from m in db.StockMovements
            join p in db.Products.IgnoreQueryFilters(["SoftDelete"]) on m.ProductId equals p.Id
            where m.CompanyId == o.CompanyId && m.ServiceOrderId == o.Id
            select new { m.At, m.Type, m.Quantity, m.ByUserId, p.Name, m.Reason }).ToListAsync(ct);
        foreach (var move in movements)
        {
            var action = move.Type switch
            {
                MovementType.ServiceUse or MovementType.SupplyUse => "Se descontó del stock",
                MovementType.Reserve => "Se reservó",
                MovementType.ReleaseReservation => "Se liberó la reserva",
                _ => move.Reason
            };
            events.Add(new(move.At, "Inventario", $"{action} · {move.Quantity:0.###} × {move.Name}",
                move.ByUserId is { } by ? names.Name(by) : ""));
        }
        foreach (var legacy in o.Parts.Where(p => p.ImportedPart && p.ConfirmedAt.HasValue))
        {
            var name = lines.Single(x => x.Id == legacy.Id).Name;
            events.Add(new(legacy.ConfirmedAt!.Value, "Inventario", $"Repuesto registrado · {legacy.Quantity:0.###} × {name ?? "Repuesto"}",
                legacy.ConfirmedByUserId is { } actor ? names.Name(actor) : ""));
        }
        var key = o.Id.ToString();
        var access = await db.AuditLogs.Where(a => a.CompanyId == o.CompanyId && a.EntityType == "ServiceOrder" &&
            a.EntityId == key && a.Action == "service.secrets_viewed")
            .Select(a => new { a.OccurredAt, a.UserName }).ToListAsync(ct);
        events.AddRange(access.Select(a => new OrderEvent(a.OccurredAt, "Acceso", $"{a.UserName} vio la clave", "")));

        static string Money(decimal amount) => "$" + amount.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("es-EC"));
        if (o.AdvancePaid > 0)
            events.Add(new(o.ReceivedAt, "Cobro", $"Abono de {Money(o.AdvancePaid)} · {o.AdvanceMethod}", names.Name(o.ReceivedByUserId)));
        if (o.DeliveredAt is { } at && totals.Paid > o.AdvancePaid)
            events.Add(new(at, "Cobro", $"Pago de {Money(totals.Paid - o.AdvancePaid)} · {o.BoardPaymentMethod ?? "Caja"}",
                o.DeliveredByUserId is { } who ? names.Name(who) : ""));
        return events.OrderByDescending(x => x.At).ToArray();
    }
}
