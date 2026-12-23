using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Visits;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;
using Nexo.Domain.Visits;

namespace Nexo.Api.Modules;

internal sealed class VisitMessenger(ISystemDbContext db, Evolution evo, IEmailSender mail, IDataProtectionProvider protection,
    IConfiguration config, ILogger<VisitMessenger> logger)
{
    public async Task<IResult> After(Result<FieldVisitResponse> changed, string? kind, CancellationToken ct)
    {
        if (changed.IsFailure || kind == null) return changed.ToHttp();
        var row = changed.Value.Visita;
        try
        {
            var sent = await Send(row.Id, kind, ct);
            return Results.Ok(changed.Value with { Whatsapp = sent.Manual, Aviso = sent.Status });
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Aviso {Kind} pendiente para {Id}: {Reason}", kind, row.Id, ex.GetType().Name);
            return Results.Ok(changed.Value with { Aviso = "No se pudo enviar el aviso." });
        }
    }

    internal async Task<(string? Manual, string? Status)> Send(Guid id, string kind, CancellationToken ct, DateOnly? expectedDate = null)
    {
        var row = await (from entry in db.Visits.AsNoTracking()
                         join c in db.Companies on entry.CompanyId equals c.Id
                         join customer in db.Customers on entry.CustomerId equals customer.Id
                         where entry.Id == id && c.Status == CompanyStatus.Active && customer.CompanyId == entry.CompanyId
                         select new { Visit = entry, Company = c, Customer = customer.Name, customer.Email, customer.AcceptsWhatsApp,
                             Phone = entry.ContactPhone ?? customer.Phone }).SingleOrDefaultAsync(ct);
        if (row == null) return (null, null);
        var v = row.Visit;
        var company = row.Company;
        var prefs = company.ReadTechnicalPreferences();
        var enabled = kind switch
        {
            "EnCamino" => v.Status == VisitStatus.Traveling,
            "VisitaReprogramada" => v.Status == VisitStatus.Rescheduled && prefs.NotifyVisitReschedule,
            "VisitaFinalizada" => v.Status == VisitStatus.Done && prefs.NotifyVisitReport,
            "RecordatorioVisita" => v.Date == expectedDate && (v.OnSiteReminder || prefs.NotifyVisitReminder) && v.Status is VisitStatus.Pending or VisitStatus.Rescheduled,
            _ => false
        };
        if (!enabled) return (null, null);

        var phone = OrderChannels.Phone(row.Phone);
        var template = prefs.OrderTemplates?.GetValueOrDefault(kind) ?? OrderMessages.Defaults[kind];
        var url = VisitDeparture.Link(protection, config, id);
        var text = OrderMessages.Render(template, v.Code, "servicio en sitio", v.CollectBalance, row.Customer, company.Name, url);
        if (kind is "VisitaReprogramada" or "RecordatorioVisita")
            text = $"Visita del {v.Date:dd/MM/yyyy} a las {v.Time:HH:mm}. " + text;
        // El recordatorio programado conserva el correo de respaldo cuando no hay operador.
        var scheduledEmail = kind == "RecordatorioVisita" && !string.IsNullOrWhiteSpace(row.Email);
        if (!row.AcceptsWhatsApp && phone != null && !scheduledEmail)
        {
            if (v.ServiceOrderId is { } orderId)
            {
                var order = await db.ServiceOrders.SingleOrDefaultAsync(o => o.CompanyId == company.Id &&
                    o.Id == orderId && o.CustomerId == v.CustomerId, ct);
                if (order != null)
                {
                    order.RecordContact($"{v.Code} · Aviso manual pendiente", "Visita · WhatsApp manual", DateTimeOffset.UtcNow);
                    await db.SaveChangesAsync(ct);
                }
            }
            return ($"https://wa.me/{phone}?text={Uri.EscapeDataString(text)}", "El cliente no aceptó avisos por WhatsApp");
        }
        if (phone != null && row.AcceptsWhatsApp)
        {
            try
            {
                if ((await evo.State(company.Id, "state", ct)).Connected)
                {
                    var sent = await evo.Request(HttpMethod.Post, "message/sendText/" + Evolution.Name(company.Id),
                        new { number = phone, text, linkPreview = false }, ct);
                    if (sent?["key"]?["id"]?.ToString() is { Length: > 0 }) return (null, "WhatsApp enviado.");
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogInformation("WhatsApp no disponible para {Id}: {Reason}", id, ex.GetType().Name);
            }
        }
        if (!string.IsNullOrWhiteSpace(row.Email) && (kind == "RecordatorioVisita" || phone == null))
        {
            var title = $"Visita {v.Code} · {company.Name}";
            await mail.SendAsync(new EmailMessage(row.Email, title, title, [text]) {
                ActionText = kind == "VisitaFinalizada" ? "Ver informe" : "Ver seguimiento", ActionUrl = url
            }, ct);
            return (null, "Correo enviado.");
        }
        return phone == null ? (null, "Sin teléfono ni correo de contacto.") :
            ($"https://wa.me/{phone}?text={Uri.EscapeDataString(text)}", null);
    }
}
