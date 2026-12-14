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

    internal static string Link(IDataProtectionProvider protection, IConfiguration config, Guid id) =>
        config["App:PublicUrl"]!.TrimEnd('/') + "/seguimiento/visita#" +
        Protector(protection).Protect(id.ToString(), TimeSpan.FromDays(7));

    private static Guid? ReadToken(HttpRequest request, IDataProtectionProvider protection)
    {
        var token = request.Headers["X-Quote-Token"].ToString();
        if (token.Length is < 32 or > 1024) return null;
        try { return Guid.TryParse(Protector(protection).Unprotect(token), out var id) ? id : null; }
        catch (CryptographicException) { return null; }
    }

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/visitas/seguimiento", async (HttpRequest request, IDataProtectionProvider protection,
            ISystemDbContext db, CancellationToken ct) =>
        {
            request.HttpContext.Response.Headers.CacheControl = "private, no-store";
            if (ReadToken(request, protection) is not { } id) return Results.NotFound();
            var row = await (from v in db.Visits.AsNoTracking()
                             join c in db.Companies on v.CompanyId equals c.Id
                             where v.Id == id && c.Status == CompanyStatus.Active
                             select new { v.Number, v.Date, v.Time, v.Status, c.Name }).SingleOrDefaultAsync(ct);
            if (row == null) return Results.NotFound();
            var stage = row.Status switch { VisitStatus.Traveling => 1, VisitStatus.Started => 2, VisitStatus.Done => 3, _ => 0 };
            return Results.Ok(new { company = row.Name, code = $"V-{row.Number:D3}", stage,
                equipment = row.Status == VisitStatus.Cancelled ? "Visita cancelada" : $"Visita en sitio · {row.Date:dd/MM/yyyy} · {row.Time:HH:mm}",
                cancelled = row.Status == VisitStatus.Cancelled });
        }).AllowAnonymous().RequireRateLimiting(EquipmentIntakeEndpoints.PublicLinkRateLimit);

        app.MapGet("/api/visitas/seguimiento/informe", async (HttpRequest request, IDataProtectionProvider protection,
            ISystemDbContext db, IUserDirectory directory, CancellationToken ct) =>
        {
            request.HttpContext.Response.Headers.CacheControl = "private, no-store";
            if (ReadToken(request, protection) is not { } id) return Results.NotFound();
            var visit = await db.Visits.AsNoTracking().SingleOrDefaultAsync(v => v.Id == id && v.Status == VisitStatus.Done &&
                db.Companies.Any(c => c.Id == v.CompanyId && c.Status == CompanyStatus.Active), ct);
            if (visit == null) return Results.NotFound();
            var report = await FieldVisits.BuildDocument(db, directory, visit, ct);
            return report.IsSuccess ? Results.File(FieldVisitPdf.Build(report.Value), "application/pdf", visit.Code + ".pdf")
                : Results.NotFound();
        }).AllowAnonymous().RequireRateLimiting(EquipmentIntakeEndpoints.PublicLinkRateLimit);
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
        var url = Link(protection, config, id);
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
