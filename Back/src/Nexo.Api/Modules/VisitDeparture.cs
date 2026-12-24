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

        app.MapGet("/api/visitas/seguimiento/informe", async (HttpRequest request, IConfiguration config, IDataProtectionProvider protection,
            ISystemDbContext db, IUserDirectory directory, IFileStore store, CancellationToken ct) =>
        {
            request.HttpContext.Response.Headers.CacheControl = "private, no-store";
            if (ReadToken(request, protection) is not { } id) return Results.NotFound();
            var visit = await db.Visits.AsNoTracking().SingleOrDefaultAsync(v => v.Id == id && v.Status == VisitStatus.Done &&
                db.Companies.Any(c => c.Id == v.CompanyId && c.Status == CompanyStatus.Active), ct);
            if (visit == null) return Results.NotFound();
            var report = await FieldVisits.BuildDocument(db, directory, store, visit, ct);
            return report.IsSuccess ? Results.File(FieldVisitPdf.Build(report.Value, config["App:PublicUrl"]!.TrimEnd('/') + "/seguimiento/visita#" + request.Headers["X-Quote-Token"]), "application/pdf", visit.Code + ".pdf")
                : Results.NotFound();
        }).AllowAnonymous().RequireRateLimiting(EquipmentIntakeEndpoints.PublicLinkRateLimit);
    }

}
