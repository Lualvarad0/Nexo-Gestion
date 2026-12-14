using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;

internal sealed class OrderNoticeWorker(IServiceScopeFactory scopes, TimeProvider clock,
    IConfiguration config, ILogger<OrderNoticeWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(Random.Shared.Next(5, 16)), clock, ct);
            try { await Process(ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogError(ex, "Error al procesar avisos de servicio"); }
        }
    }

    internal async Task Process(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ISystemDbContext>();
        var now = clock.GetUtcNow();
        var pending = db.OrderNotices.Where(n => n.Completed == null && n.Due <= now && (n.Claim == null || n.Claim < now.AddMinutes(-5)));
        // Una cabeza de cola por empresa. Ninguna ráfaga al recuperar una instancia.
        var ids = await pending.Where(n => !db.OrderNotices.Any(x => x.CompanyId == n.CompanyId &&
                x.Completed == null && (x.Due < n.Due || x.Due == n.Due && x.Id.CompareTo(n.Id) < 0)))
            .OrderBy(n => n.Due).Select(n => n.Id).Take(40).ToArrayAsync(ct);
        foreach (var id in ids)
        {
            if (await pending.Where(n => n.Id == id).ExecuteUpdateAsync(s => s
                .SetProperty(n => n.Claim, now).SetProperty(n => n.Attempts, n => n.Attempts + 1), ct) != 1) continue;
            var notice = await db.OrderNotices.SingleAsync(n => n.Id == id, ct);
            try { notice.Outcome = await Send(services, db, notice, ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log.LogWarning("Fallo de aviso {Id}, intento {Attempt}, {Error}", id, notice.Attempts, ex.GetType().Name);
                if (notice.Attempts < 3) continue;
                notice.Outcome = "Envío fallido";
            }
            notice.Completed = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task<string?> Send(IServiceProvider sp, ISystemDbContext db, OrderNotice n, CancellationToken ct)
    {
        var row = await (from order in db.ServiceOrders.AsNoTracking()
                         join customer in db.Customers on order.CustomerId equals customer.Id
                         join company in db.Companies on order.CompanyId equals company.Id
                         where order.Id == n.OrderId && order.CompanyId == n.CompanyId && customer.CompanyId == n.CompanyId &&
                               company.Status == CompanyStatus.Active
                         select new { Order = order, customer.Email, customer.Phone, Customer = customer.Name, Company = company.Name, Settings = company }).SingleOrDefaultAsync(ct);
        if (row == null || !n.Applicable(row.Order)) return null;
        var title = n.Kind switch
        {
            "Presupuesto" when row.Order.QuoteState != "Enviado" => "Copia de tu presupuesto",
            "Listo" when row.Order.Status == ServiceOrderStatus.Delivered => "Tu equipo quedó listo y ya se entregó",
            "Listo" => "Tu equipo está listo para retirar",
            "Entrega" => "Entregamos tu equipo",
            "Recibido" => "Recibimos tu equipo",
            _ => "Revisa y aprueba tu presupuesto"
        };
        var url = config["App:PublicUrl"]!.TrimEnd('/') + "/seguimiento/" + row.Order.Number + "#" + n.Version;
        var template = row.Settings.ReadTechnicalPreferences().OrderTemplates?.GetValueOrDefault(n.Kind) ?? OrderMessages.Defaults[n.Kind];
        var text = OrderMessages.Render(template, row.Order, row.Customer, row.Company, url);
        n.Body = text;
        var evo = sp.GetRequiredService<Evolution>();
        var attempted = false;
        try
        {
            var state = await evo.State(n.CompanyId, "state", ct);
            n.Fallback = !state.Connected && OrderChannels.Phone(row.Phone) != null;
            if (OrderChannels.Select(state.Connected, row.Phone, row.Email) == MessageChannel.Evolution)
            {
                attempted = true;
                await evo.Configure(n.CompanyId, ct);
                var sent = await evo.Request(HttpMethod.Post, "message/sendText/" + Evolution.Name(n.CompanyId),
                    new { number = OrderChannels.Phone(row.Phone), text, linkPreview = false }, ct);
                if (sent?["key"]?["id"]?.ToString() is { Length: > 0 } id)
                {
                    n.Sent(id, OrderChannels.Phone(row.Phone)!);
                    return "WhatsApp · enviado";
                }
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            n.Fallback = true;
            if (!attempted)
                await sp.GetRequiredService<MessagingAlert>().Notify(n.CompanyId, "No se pudo consultar WhatsApp para " + row.Order.Code, ct);
            log.LogWarning("Evolution no disponible para el aviso {Id}: {Type}", n.Id, ex.GetType().Name);
        }
        if (attempted)
        {
            n.UpdateState("ERROR", clock.GetUtcNow());
            n.Fallback = true;
            await sp.GetRequiredService<MessagingAlert>().Notify(n.CompanyId, "No se pudo enviar el aviso de " + row.Order.Code, ct);
        }
        var channel = OrderChannels.Select(false, row.Phone, row.Email);
        if (channel == MessageChannel.Manual || attempted) return "WhatsApp · envío manual pendiente";
        if (channel == MessageChannel.Unavailable || string.IsNullOrWhiteSpace(row.Email))
        {
            log.LogWarning("Sin canal disponible para {Code} · {Kind}", row.Order.Code, n.Kind);
            return "Sin canal disponible";
        }
        try
        {
            await sp.GetRequiredService<IEmailSender>().SendAsync(new EmailMessage(row.Email, title + " · " + row.Order.Code,
                title, [text]) { ActionText = "Ver seguimiento", ActionUrl = url, PropagateFailure = true }, ct);
            return "Correo · enviado";
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            n.UpdateState("ERROR", clock.GetUtcNow());
            n.Fallback = true;
            await sp.GetRequiredService<MessagingAlert>().Notify(n.CompanyId, "Falló el correo de " + row.Order.Code, ct);
            return "Correo · fallido";
        }
    }
}
