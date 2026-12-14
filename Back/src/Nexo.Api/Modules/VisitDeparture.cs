using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Visits;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;
using Nexo.Domain.Visits;
using System.Security.Cryptography;

namespace Nexo.Api.Modules;

internal static class VisitDeparture
{
    private static ITimeLimitedDataProtector Protector(IDataProtectionProvider provider) =>
        provider.CreateProtector("visits.tracking.v1").ToTimeLimitedDataProtector();

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/visitas/seguimiento", async (HttpRequest request, IDataProtectionProvider protection,
            ISystemDbContext db, CancellationToken ct) =>
        {
            Guid id;
            try
            {
                if (!Guid.TryParse(Protector(protection).Unprotect(request.Headers["X-Quote-Token"].ToString()), out id))
                    return Results.NotFound();
            }
            catch (CryptographicException) { return Results.NotFound(); }
            var row = await (from v in db.Visits.AsNoTracking()
                             join c in db.Companies on v.CompanyId equals c.Id
                             where v.Id == id && c.Status == CompanyStatus.Active
                             select new { v.Number, v.Date, v.Time, v.Status, c.Name }).SingleOrDefaultAsync(ct);
            if (row == null) return Results.NotFound();
            var stage = row.Status switch { VisitStatus.Traveling => 1, VisitStatus.Started => 2, VisitStatus.Done => 3, _ => 0 };
            return Results.Ok(new { company = row.Name, code = $"V-{row.Number:D3}", stage,
                equipment = row.Status == VisitStatus.Cancelled ? "Visita cancelada" : $"Visita en sitio · {row.Date:dd/MM/yyyy} · {row.Time:HH:mm}",
                cancelled = row.Status == VisitStatus.Cancelled });
        }).AllowAnonymous();
    }

    public static async Task<IResult> Send(Guid id, FieldVisitVersion body, FieldVisits service,
        ITenantContext tenant, IAppDbContext db, Evolution evo, IDataProtectionProvider protection,
        IConfiguration config, CancellationToken ct)
    {
        var result = await service.Move(id, body.RowVersion, "salir", null, null, ct);
        if (result.IsFailure) return result.ToHttp();
        var visit = result.Value.Visita;
        var company = await db.Companies.SingleAsync(c => c.Id == tenant.CompanyId, ct);
        var phone = OrderChannels.Phone(visit.Telefono);
        if (phone == null) return result.ToHttp();
        var template = company.ReadTechnicalPreferences().OrderTemplates?.GetValueOrDefault("EnCamino") ?? OrderMessages.Defaults["EnCamino"];
        var token = Protector(protection).Protect(id.ToString(), TimeSpan.FromDays(7));
        var url = config["App:PublicUrl"]!.TrimEnd('/') + "/seguimiento/visita#" + token;
        var text = OrderMessages.Render(template, visit.Orden ?? visit.Codigo, visit.Tipo, visit.Saldo, visit.Cliente, company.Name, url);
        try
        {
            if ((await evo.State(company.Id, "state", ct)).Connected)
            {
                var sent = await evo.Request(HttpMethod.Post, "message/sendText/" + Evolution.Name(company.Id),
                    new { number = phone, text, linkPreview = false }, ct);
                if (sent?["key"]?["id"]?.ToString() is { Length: > 0 }) return result.ToHttp();
            }
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
        {
            // La salida ya quedó registrada. El técnico puede continuar por el enlace manual.
        }
        return Results.Ok(result.Value with { Whatsapp = $"https://wa.me/{phone}?text={Uri.EscapeDataString(text)}" });
    }
}
