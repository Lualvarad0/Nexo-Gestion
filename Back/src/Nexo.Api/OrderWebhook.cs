using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Service;

internal static class OrderWebhook
{
    internal static string Secret(string key, string instance) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(instance)));

    private static string? Text(JsonNode? data, string key) => data is JsonObject o ? o[key]?.ToString() : null;

    internal static async Task<IResult> Receive(HttpRequest request, Evolution evo, ISystemDbContext db,
        TimeProvider time, MessagingAlert alerts, CancellationToken ct)
    {
        if (evo.Key.Length == 0 || !request.Headers.TryGetValue("X-Nexo-Key", out var auth))
            return Results.Unauthorized();
        if (await request.ReadFromJsonAsync<JsonNode>(ct) is not JsonObject payload ||
            Text(payload,"instance") is not { } instance || !instance.StartsWith("nexo-") ||
            !Guid.TryParseExact(instance[5..], "N", out var tenant) ||
            !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(auth.ToString()),
                Encoding.UTF8.GetBytes(Secret(evo.Key, instance)))) return Results.Unauthorized();
        var kind = Text(payload,"event")?.Replace('_','.').ToLowerInvariant();
        if (kind == "connection.update" && Text(payload["data"], "state") == "close")
        {
            await alerts.Notify(tenant, "Se desconectó la instancia del taller", ct);
            return Results.Ok();
        }
        var failures = new HashSet<OrderNotice>();
        var items = payload["data"] is JsonArray list ? list.ToArray() : new[] { payload["data"] };
        var seen = new HashSet<string>();
        foreach (var data in items.OfType<JsonObject>())
        {
            var key = data["key"] ?? data;
            var id = Text(data,"keyId") ?? Text(key,"id");
            if (id is not { Length: > 0 and <= 160 }) continue;
            var now = time.GetUtcNow();
            if (kind == "messages.update")
            {
                var notice = await db.OrderNotices.SingleOrDefaultAsync(n => n.CompanyId == tenant && n.ProviderId == id, ct);
                if (notice == null) continue;
                var failed = notice.Failed;
                notice.UpdateState(Text(data,"status") ?? Text(data["update"],"status") ?? "", now);
                if (!failed && notice.Failed) failures.Add(notice);
            }
            else if (kind == "messages.upsert" && Text(key,"fromMe")?.ToLowerInvariant() == "false")
            {
                if (!seen.Add(id)) continue;
                var jid = Text(key,"remoteJid");
                if (jid?.EndsWith("@lid") == true) jid = Text(key,"remoteJidAlt");
                if (jid?.EndsWith("@s.whatsapp.net") != true) continue;
                var phone = OrderChannels.Phone(jid.Split('@')[0]);
                if (phone == null) continue;
                var msg = data["message"] as JsonObject;
                var body = Text(msg,"conversation") ?? Text(msg?["extendedTextMessage"],"text") ??
                    Text(msg?["imageMessage"],"caption") ?? (msg == null ? null : "Mensaje multimedia");
                if (string.IsNullOrWhiteSpace(body)) continue;
                var reply = Text((msg?["extendedTextMessage"] as JsonObject)?["contextInfo"],"stanzaId");
                var orders = db.OrderNotices.Where(n => n.CompanyId == tenant && n.Destination == phone &&
                    (reply == null || n.ProviderId == reply)).OrderByDescending(n => n.Completed).Select(n => n.OrderId);
                var orderId = await orders.FirstOrDefaultAsync(ct);
                var order = await db.ServiceOrders.SingleOrDefaultAsync(o => o.Id == orderId && o.CompanyId == tenant &&
                    o.CancellationReason == null, ct);
                if (order == null || await db.ServiceOrders.AnyAsync(o => o.CompanyId == tenant &&
                    o.Notes.Any(n => n.ExternalId == id), ct)) continue;
                order.RecordContact(body[..Math.Min(body.Length, 2000)], "WhatsApp · cliente", now, externalId: id);
            }
        }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.StatusCode(503); }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        { return Results.StatusCode(503); }
        foreach (var failed in failures.Where(n => n.Failed))
            await alerts.Notify(tenant, "Falló un aviso de " + failed.Kind, ct);
        return Results.Ok();
    }
}
