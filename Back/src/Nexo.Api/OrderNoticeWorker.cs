using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;
using Nexo.Api.Identity;

internal sealed class OrderNoticeWorker(IServiceScopeFactory scopes, TimeProvider clock,
    IConfiguration config, ILogger<OrderNoticeWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10), clock);
        while (await timer.WaitForNextTickAsync(ct))
        {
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
        var ids = await pending.OrderBy(n => n.Due).Select(n => n.Id).Take(40).ToArrayAsync(ct);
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
                         select new { Order = order, customer.Email, customer.Phone, Company = company.Name }).SingleOrDefaultAsync(ct);
        if (row == null || !n.Applicable(row.Order)) return null;
        var title = n.Kind switch
        {
            "Presupuesto" when row.Order.QuoteState != "Enviado" => "Copia de tu presupuesto",
            "Listo" when row.Order.Status == ServiceOrderStatus.Delivered => "Tu equipo quedó listo y ya se entregó",
            "Listo" => "Tu equipo está listo para retirar",
            "Entrega" => "Entregamos tu equipo",
            "Recordatorio" => "Tu presupuesto sigue pendiente de aprobación",
            _ => "Revisa y aprueba tu presupuesto"
        };
        var url = config["App:PublicUrl"]!.TrimEnd('/') + "/presupuesto#" + n.Version;
        var digits = string.Concat((row.Phone ?? "").Where(char.IsAsciiDigit));
        if (digits.StartsWith("09") && digits.Length == 10) digits = "593" + digits[1..];
        var whatsapp = sp.GetRequiredService<OrderWhatsApp>();
        if (digits.Length >= 10 && whatsapp.Enabled &&
            await whatsapp.Notify(digits, row.Company, row.Order.Code, title, url, ct)) return "WhatsApp · enviado";
        if (string.IsNullOrWhiteSpace(row.Email))
        {
            log.LogWarning("Sin canal disponible para {Code} · {Kind}", row.Order.Code, n.Kind);
            return "Sin canal disponible";
        }
        await sp.GetRequiredService<IEmailSender>().SendAsync(new EmailMessage(row.Email, title + " · " + row.Order.Code,
            title, [row.Company + " · Orden " + row.Order.Code])
            { ActionText = "Ver presupuesto", ActionUrl = url, PropagateFailure = true }, ct);
        return "Correo · enviado";
    }
}
