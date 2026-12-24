using Microsoft.EntityFrameworkCore;
using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Identity;
using Nexo.Domain.Common;
using Nexo.Domain.Customers;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Identity;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Api.Modules;

/// <summary>Primer ingreso después de crear la cuenta: datos de la empresa (solo el propietario).</summary>
internal static class OnboardingEndpoints
{
    internal sealed record CompanyForm(string? Name, string? LegalName, string? TaxId, string? City, string? Phone, string? Address,
        BusinessActivity? Activity, string? ReceiptFormat, string? Logo = null, bool RemoveLogo = false);

    /// <summary>El logo se recorta y se reduce al guardarlo, por eso aquí se acepta un archivo mayor que en Configuración.</summary>
    private const int MaxLogoUpload = 2 * 1024 * 1024;

    public static void MapOnboarding(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/onboarding").WithTags("Primer ingreso").RequireAuthorization(NexoPolicies.CompanyMember);
        group.MapGet("", async (NexoDbContext db, ICurrentUser user, ITenantContext tenant, IUserDirectory directory, IAppLinks links, CancellationToken ct) =>
        {
            var company = await db.Companies.AsNoTracking().SingleAsync(c => c.Id == tenant.CompanyId, ct);
            var invitation = await db.Invitations.AsNoTracking().Where(i => i.AcceptedUserId == user.UserId).OrderByDescending(i => i.AcceptedAt).FirstOrDefaultAsync(ct);
            return Results.Ok(new
            {
                companyName = company.Name,
                isOwner = IsOwner(user),
                invitedBy = invitation is null ? InvitationEmail.Developer : await InvitationNames.InviterAsync(invitation, directory, ct),
                supportEmail = links.SupportEmail,
            });
        });
        group.MapGet("/company", async (NexoDbContext db, ICurrentUser user, ITenantContext tenant, CancellationToken ct) =>
            IsOwner(user) ? Results.Ok(View(await db.Companies.AsNoTracking().SingleAsync(c => c.Id == tenant.CompanyId, ct))) : OnlyOwner());
        group.MapPut("/company", SaveCompany);
        FirstSteps.Map(group);
    }

    internal static bool IsOwner(ICurrentUser user) => user.Role == CompanyRole.CompanyOwner && !user.IsSupportSession;

    internal static IResult OnlyOwner() => Error.Forbidden("onboarding.owner", "Solo el propietario puede revisar los datos de la empresa.").ToProblem();

    private static async Task<IResult> SaveCompany(CompanyForm form, NexoDbContext db, ICurrentUser user, ITenantContext tenant, TimeProvider clock, CancellationToken ct)
    {
        if (!IsOwner(user)) return OnlyOwner();
        if (Check(form) is { } error) return error.ToProblem();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Misma fila y mismo bloqueo que Configuración → Empresa, para no pisar un cambio simultáneo.
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM companies WHERE id = {tenant.CompanyId} FOR UPDATE", ct);
        var company = await db.Companies.SingleAsync(c => c.Id == tenant.CompanyId, ct);
        var updated = company.UpdateIdentity(form.Name!, form.LegalName!, form.TaxId, form.Address, form.City, form.Phone, company.ContactEmail, company.FoundedOn,
            company.LogoInitials, company.LogoBackground);
        if (updated.IsFailure) return updated.Error!.ToProblem();
        company.SetTechnicalPreferences(company.ReadTechnicalPreferences() with { Activity = form.Activity, ReceiptFormat = form.ReceiptFormat });
        if (form.RemoveLogo) company.RemoveLogo();
        else if (form.Logo is { Length: > 0 })
        {
            var image = CompanyConfiguration.Normalize(form.Logo, MaxLogoUpload, webp: false);
            if (image is null || company.SetLogo(image, "image/jpeg").IsFailure)
                return Invalid("logo", "Elige una imagen PNG o JPG de hasta 2 MB.").ToProblem();
        }
        (await db.CompanyOnboardings.SingleOrDefaultAsync(ct))?.ReviewCompany(clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(View(company));
    }

    private static Error? Check(CompanyForm form)
    {
        if (string.IsNullOrWhiteSpace(form.Name) || form.Name.Length > 120) return Invalid("name", "Escribe el nombre comercial (hasta 120 caracteres).");
        if (string.IsNullOrWhiteSpace(form.LegalName) || form.LegalName.Length > 160) return Invalid("legalName", "Escribe la razón social (hasta 160 caracteres).");
        if (!string.IsNullOrWhiteSpace(form.TaxId))
        {
            var number = form.TaxId.Trim();
            var kind = CustomerIdentification.Infer(number);
            if (kind is not (IdentificationType.Ruc or IdentificationType.RucNatural)) return Invalid("taxId", "El RUC tiene 13 dígitos.");
            if (CustomerIdentification.Check(kind, number) is { Valid: false } check) return Invalid("taxId", check.Message ?? "Revisa el RUC.");
        }
        if (form.City?.Length > 80) return Invalid("city", "La ciudad admite hasta 80 caracteres.");
        if (form.Phone?.Length > 30) return Invalid("phone", "El teléfono admite hasta 30 caracteres.");
        if (form.Address?.Length > 250) return Invalid("address", "La dirección admite hasta 250 caracteres.");
        if (form.Activity is not { } activity || !Enum.IsDefined(activity)) return Invalid("activity", "Elige el tipo de negocio.");
        return ReceiptFormats.All.Contains(form.ReceiptFormat) ? null : Invalid("receiptFormat", "Elige el tamaño del recibo.");
    }

    private static Error Invalid(string field, string message) =>
        Error.Validation("onboarding." + field, message) with { Details = new Dictionary<string, string[]> { [field] = [message] } };

    private static object View(Company company)
    {
        var preferences = company.ReadTechnicalPreferences();
        return new
        {
            company.Name, company.LegalName, taxId = company.TaxId ?? "", city = company.City ?? "", phone = company.Phone ?? "", address = company.Address ?? "",
            activity = preferences.Activity, receiptFormat = preferences.EffectiveReceiptFormat(), company.LogoInitials, company.LogoBackground,
            logo = company.LogoImage is null ? null : $"data:{company.LogoContentType};base64,{Convert.ToBase64String(company.LogoImage)}",
        };
    }
}
