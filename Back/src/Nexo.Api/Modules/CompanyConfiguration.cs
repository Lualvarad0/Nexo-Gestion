using ImageMagick;
using Nexo.Application.Settings;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Api.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Customers;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Identity;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Api.Modules;

internal static class CompanyConfiguration
{
    internal record Office(Guid? Id, string Name, string Address, string Phone, string Manager, bool Main);
    internal record Identity(string Name, string LegalName, string TaxId, string Address, string City, string Phone,
        string WhatsApp, string Email, string Website, string Hours, string Zone, Office[] Branches);
    internal record TaxSettings(decimal Rate, bool Included, string Rounding, string[] Methods, string[] Lists);
    internal record Draft(uint RowVersion, Identity Identity, string? Logo = null, bool RemoveLogo = false, WorkshopConfiguration? Workshop = null, TaxSettings? Sales = null);
    internal record DocumentSettings(string ReceiptFormat);
    internal record LogoChange(uint RowVersion, string Logo);

    public static void Map(RouteGroupBuilder settings)
    {
        settings.MapGet("/brand/{slug}", async (string slug, ISystemDbContext db, CancellationToken ct) =>
        {
            var c = await db.Companies.Where(x => x.Slug == slug && x.Status == CompanyStatus.Active)
                .Select(x => new { x.LogoImage, x.LogoContentType }).SingleOrDefaultAsync(ct);
            return c?.LogoImage == null ? Results.NoContent() : Results.File(c.LogoImage, c.LogoContentType);
        }).AllowAnonymous();
        settings.MapGet("/price-lists", async (NexoDbContext db, ITenantContext tenant, CancellationToken ct) =>
            (await db.Companies.SingleAsync(x => x.Id == tenant.CompanyId, ct)).ReadTechnicalPreferences().PriceLists())
            .RequireAuthorization(NexoPolicies.CompanyMember);
        // Tamaño del comprobante: se elige en el primer ingreso y se cambia en Configuración → Documentos.
        var documents = settings.MapGroup("/documents").RequireAuthorization(NexoPolicies.CompanyAdministrator);
        documents.MapGet("", async (NexoDbContext db, ITenantContext tenant, CancellationToken ct) =>
            new DocumentSettings((await db.Companies.AsNoTracking().SingleAsync(x => x.Id == tenant.CompanyId, ct)).ReadTechnicalPreferences().EffectiveReceiptFormat()));
        documents.MapPut("", async (DocumentSettings body, NexoDbContext db, ITenantContext tenant, TimeProvider clock, CancellationToken ct) =>
        {
            if (!ReceiptFormats.All.Contains(body.ReceiptFormat)) return Invalid("Elige A5, A4 o ticket de 80 mm.");
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM companies WHERE id = {tenant.CompanyId} FOR UPDATE", ct);
            var company = await db.Companies.SingleAsync(x => x.Id == tenant.CompanyId, ct);
            company.SetTechnicalPreferences(company.ReadTechnicalPreferences() with { ReceiptFormat = body.ReceiptFormat });
            (await db.CompanyOnboardings.SingleOrDefaultAsync(ct))?.ReviewDocuments(clock.GetUtcNow());
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.Ok(body);
        });
        settings.MapGet("/plan", (IHandler<MyPlanQuery, MyPlan> h, CancellationToken ct) => h.Run(new MyPlanQuery(), ct))
            .RequireAuthorization(NexoPolicies.CompanyAdministrator);
        var group = settings.MapGroup("/configuration").RequireAuthorization(NexoPolicies.CompanyAdministrator);
        group.MapGet("", (NexoDbContext db, ITenantContext tenant, CancellationToken ct) => Run(db, tenant, null, null, null, ct));
        group.MapPut("", (Draft body, NexoDbContext db, ITenantContext tenant, CancellationToken ct) =>
            Run(db, tenant, body.RowVersion, body, body.RemoveLogo ? "" : body.Logo, ct));
        group.MapPost("/logo", (LogoChange body, NexoDbContext db, ITenantContext tenant, CancellationToken ct) =>
            Run(db, tenant, body.RowVersion, null, body.Logo, ct));
        group.MapDelete("/logo", (uint rowVersion, NexoDbContext db, ITenantContext tenant, CancellationToken ct) =>
            Run(db, tenant, rowVersion, null, "", ct));
    }

    private static IResult Invalid(string message) => Results.Problem(statusCode: 400, detail: message);

    private static async Task<IResult> Run(NexoDbContext db, ITenantContext tenant, uint? version,
        Draft? draft, string? logo, CancellationToken ct)
    {
        if (tenant.CompanyId is not Guid id) return Results.Forbid();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var rows = await db.Database.SqlQuery<long>($"SELECT xmin::text::bigint AS \"Value\" FROM companies WHERE id={id} FOR UPDATE").ToListAsync(ct);
        if (rows.Count != 1) return Results.Forbid();
        if (version.HasValue && rows[0] != version)
            return Results.Problem(statusCode: 409, detail: "Otra persona cambió esta configuración");
        var c = await db.Companies.SingleAsync(x => x.Id == id, ct);
        var prefs = c.ReadTechnicalPreferences();
        var offices = await db.Branches.Where(x => x.CompanyId == id && x.IsActive).OrderBy(x => x.Id).ToListAsync(ct);
        var main = prefs.Details?.MainBranch ?? offices.FirstOrDefault(b => b.Name.StartsWith("Matriz", StringComparison.OrdinalIgnoreCase))?.Id
            ?? offices.FirstOrDefault()?.Id ?? Guid.Empty;
        if (draft?.Sales is {} tax)
        {
            if (tax.Rate is < 0 or > 100 || decimal.Round(tax.Rate, 2) != tax.Rate ||
                tax.Rounding is not ("Centavos" or "Unidad")) return Invalid("Revisa el IVA y el redondeo.");
            if (tax.Methods is not { Length: > 0 } || !tax.Methods.Any(TechnicalPreferences.SupportedPaymentMethods.Contains) ||
                tax.Methods.Any(m => m != "Crédito" && !TechnicalPreferences.SupportedPaymentMethods.Contains(m)))
                return Invalid("Habilita al menos una forma de cobro inmediato.");
            if (tax.Lists is not { Length: > 0 and <= 100 } || tax.Lists.Any(l => string.IsNullOrWhiteSpace(l) || l.Length > 80))
                return Invalid("Agrega una lista de precios con un nombre de hasta 80 caracteres.");
            var lists = tax.Lists.Select(l => l.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (lists.Length != tax.Lists.Length) return Invalid("Hay listas de precios repetidas.");
            prefs = prefs with { ServiceVat = tax.Rate, PaymentMethods = tax.Methods.Distinct().ToArray(),
                Sales = new(tax.Included, tax.Rounding, lists) };
            c.SetTechnicalPreferences(prefs);
        }
        else if (draft?.Workshop != null)
        {
            var invalid = await draft.Workshop.Apply(db, c, ct);
            if (invalid != null) return Invalid(invalid);
            db.Entry(c).Property(x => x.TechnicalPreferencesJson).IsModified = true;
            prefs = c.ReadTechnicalPreferences();
        }
        else if (draft != null)
        {
            var d = draft.Identity;
            if (d == null || string.IsNullOrWhiteSpace(d.Name) || d.Name.Length > 120 || string.IsNullOrWhiteSpace(d.LegalName)
                || d.LegalName.Length > 160 || d.Address?.Length > 250 || d.City?.Length > 80 || d.Phone?.Length > 30 ||
                d.Email?.Length > 200 || !System.Net.Mail.MailAddress.TryCreate(d.Email, out _) ||
                !TimeZoneInfo.TryFindSystemTimeZoneById(d.Zone ?? "", out _) || d.Hours?.Length > 500 ||
                d.WhatsApp?.Length > 30 || d.Website?.Length > 300 || !string.IsNullOrEmpty(d.Website) &&
                (!Uri.TryCreate(d.Website, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https")))
                return Invalid("Revisa los datos, el correo, el sitio web y la zona horaria.");
            if (!string.IsNullOrWhiteSpace(d.TaxId))
            {
                var kind = CustomerIdentification.Infer(d.TaxId);
                if (kind is not (IdentificationType.Ruc or IdentificationType.RucNatural) ||
                    !CustomerIdentification.Check(kind, d.TaxId).Valid) return Invalid("Revisa el RUC.");
            }
            if (d.Branches == null || d.Branches.Length > 100 || d.Branches.Count(x => x.Main) != 1 ||
                main != Guid.Empty && !d.Branches.Any(x => x.Main && x.Id == main) ||
                d.Branches.Where(x => x.Id != null).GroupBy(x => x.Id).Any(g => g.Count() > 1))
                return Invalid("Debes conservar la sucursal principal.");
            // Solo cuenta lo que se suma: guardar los datos con las sucursales que ya tenía siempre se puede.
            if (d.Branches.Length > offices.Count(o => o.IsActive) &&
                await PlanLimits.CheckBranchesAsync(db, id, d.Branches.Length - offices.Count(o => o.IsActive), ct) is { } full) return full.ToProblem();
            var contacts = new Dictionary<Guid, BranchContact>();
            foreach (var item in d.Branches)
            {
                if (string.IsNullOrWhiteSpace(item.Name) || item.Name.Length > 120 || item.Address?.Length > 250 ||
                    item.Manager?.Length > 120 || item.Phone?.Length > 30) return Invalid("Revisa las sucursales.");
                var branch = offices.SingleOrDefault(x => x.Id == item.Id);
                if (branch == null)
                {
                    if (item.Id != null) return Invalid("Sucursal desconocida.");
                    branch = Branch.Create(item.Name, Guid.NewGuid().ToString("N"), d.City, item.Address);
                    db.Branches.Add(branch);
                    offices.Add(branch);
                }
                else branch.Update(item.Name, branch.City, item.Address, true);
                if (item.Main) main = branch.Id;
                contacts[branch.Id] = new(item.Phone ?? "", item.Manager ?? "");
            }
            foreach (var b in offices.Where(x => !contacts.ContainsKey(x.Id))) b.Update(b.Name, b.City, b.Address, false);
            c.UpdateIdentity(d.Name, d.LegalName, d.TaxId, d.Address, d.City, d.Phone, d.Email!, c.FoundedOn, c.LogoInitials, c.LogoBackground);
            c.SetTimeZone(d.Zone!);
            prefs = prefs with { Details = new(d.WhatsApp ?? "", d.Website ?? "", d.Hours ?? "", main, contacts) };
            c.SetTechnicalPreferences(prefs);
            db.Entry(c).Property(x => x.TechnicalPreferencesJson).IsModified = true;
        }
        if (logo == "") c.RemoveLogo();
        else if (logo != null)
        {
            var image = Normalize(logo);
            if (image == null || c.SetLogo(image, "image/jpeg").IsFailure)
                return Invalid("Elige una imagen PNG, JPG o WebP de hasta 300 KB.");
        }
        if (version.HasValue) await db.SaveChangesAsync(ct);
        var rowVersion = await db.Database.SqlQuery<long>($"SELECT xmin::text::bigint AS \"Value\" FROM companies WHERE id={id}").SingleAsync(ct);
        var workshop = await WorkshopConfiguration.Read(db, id, prefs, ct);
        await transaction.CommitAsync(ct);
        var extra = prefs.Details;
        return Results.Ok(new
        {
            rowVersion, c.Slug, workshop,
            sales = new TaxSettings(prefs.PricePolicy().Rate, prefs.PricePolicy().Included, prefs.PricePolicy().Rounding,
                prefs.EffectiveSalesMethods().ToArray(), prefs.PriceLists()),
            logo = c.LogoImage == null ? null : $"data:{c.LogoContentType};base64,{Convert.ToBase64String(c.LogoImage)}",
            identity = new Identity(c.Name, c.LegalName, c.TaxId ?? "", c.Address ?? "", c.City ?? "", c.Phone ?? "",
                extra?.WhatsApp ?? "", c.ContactEmail, extra?.Website ?? "", extra?.Hours ?? "", c.TimeZone,
                offices.Where(b => b.IsActive).OrderByDescending(b => b.Id == main).Select(b =>
                {
                    var contact = extra?.Contacts.GetValueOrDefault(b.Id);
                    return new Office(b.Id, b.Name, b.Address ?? "", contact?.Phone ?? "", contact?.Manager ?? "", b.Id == main);
                }).ToArray())
        });
    }

    internal static byte[]? Normalize(string data, int maxBytes = Company.MaxLogoBytes, bool webp = true)
    {
        if (data.Length > maxBytes / 3 * 4 + 200) return null;
        try
        {
            var bytes = Convert.FromBase64String(data[(data.IndexOf(',') + 1)..]);
            if (bytes.Length < 12 || bytes.Length > maxBytes) return null;
            var info = new MagickImageInfo(bytes);
            if (info.Format is not (MagickFormat.Jpeg or MagickFormat.Png) && !(webp && info.Format == MagickFormat.WebP)
                || (long)info.Width * info.Height > 24000000) return null;
            using var image = new MagickImage(bytes);
            image.AutoOrient();
            var side = Math.Min(image.Width, image.Height);
            image.Crop(side, side, Gravity.Center);
            image.Resize(400, 400);
            image.BackgroundColor = MagickColors.White;
            image.Alpha(AlphaAction.Remove);
            image.Strip();
            image.Quality = 90;
            return image.ToByteArray(MagickFormat.Jpeg);
        }
        catch (Exception e) when (e is FormatException or MagickException or ArgumentException) { return null; }
    }
}
