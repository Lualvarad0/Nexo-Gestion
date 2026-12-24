using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Nexo.Domain.Common;

namespace Nexo.Domain.Platform;

public enum CompanyStatus { Pending, Active, Suspended, Archived }

public enum BusinessActivity { MobileRepair, ComputerRepair, ElectronicsRetail, FieldServices, Other, TechnicalService }

/// <summary>Cómo administra la empresa su inventario (prototipo: paso «Inventario» del alta).</summary>
public enum InventoryMode { OwnLocations, ThirdPartyWarehouse, Mixed }

/// <summary>Empresa cliente: su espacio de trabajo aislado. Su Id es el identificador de inquilino (company_id).</summary>
public sealed partial class Company : AuditableEntity
{
    public const decimal DefaultCardSurchargePercent = 6m;

    private Company() { }

    public string Name { get; private set; } = "";
    public string LegalName { get; private set; } = "";
    public string Slug { get; private set; } = "";
    public string? TaxId { get; private set; }
    public string Country { get; private set; } = "Ecuador";
    public string ContactName { get; private set; } = "";
    public string ContactEmail { get; private set; } = "";
    public string? City { get; private set; }
    public string? Phone { get; private set; }
    /// <summary>Clave de su plan. Nula: sin plan, no puede activarse.</summary>
    public string? PlanKey { get; private set; }
    /// <summary>Se carga siempre junto con la empresa.</summary>
    public Plan? Plan { get; private set; }
    /// <summary>Cómo tiene su plan. Nula exactamente cuando no tiene plan.</summary>
    public Subscription? Subscription { get; private set; }
    public CompanyStatus Status { get; private set; } = CompanyStatus.Pending;
    public string? StatusReason { get; private set; }
    public InventoryMode InventoryMode { get; private set; } = InventoryMode.OwnLocations;
    public decimal CardSurchargePercent { get; private set; } = DefaultCardSurchargePercent;
    public decimal? MetaMensual { get; private set; }
    public string TimeZone { get; private set; } = "America/Guayaquil";
    public string Currency { get; private set; } = "USD";
    public string LogoInitials { get; private set; } = "";
    public string LogoBackground { get; private set; } = "#2563EB";
    public string PrimaryColor { get; private set; } = "Azul Nexo";
    public bool IsTest { get; private set; }

    public static Result<Company> Create(string name, string legalName, string slug, string contactName, string contactEmail,
        string country, InventoryMode inventoryMode)
    {
        slug = slug.Trim().ToLowerInvariant();
        if (!SlugPattern().IsMatch(slug))
            return Error.Validation("company.slug_invalid", "El identificador solo admite minúsculas, números y guiones.");
        return new Company
        {
            Name = name.Trim(),
            LegalName = legalName.Trim(),
            Slug = slug,
            ContactName = contactName.Trim(),
            ContactEmail = contactEmail.Trim().ToLowerInvariant(),
            Country = country.Trim(),
            InventoryMode = inventoryMode,
            IsTest = IsTestIdentifier(slug, name),
            LogoInitials = Initials(name),
        };
    }

    public static bool IsTestIdentifier(string slug, string name) =>
        slug.StartsWith("ws-prueba-e2e", StringComparison.OrdinalIgnoreCase) ||
        slug.StartsWith("ws-ferreteria-e2e", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("E2E", StringComparison.OrdinalIgnoreCase);

    /// <summary>Propone un identificador «ws-nombre» sin tildes ni símbolos, como en el prototipo.</summary>
    public static string SuggestSlug(string name)
    {
        var decomposed = name.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var plain = new string(decomposed
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .ToArray());
        return "ws-" + NonAlphanumeric().Replace(plain, "-").Trim('-');
    }

    public void UpdateBasics(string name, string legalName, string contactEmail, string country)
    {
        Name = name.Trim();
        LegalName = legalName.Trim();
        ContactEmail = contactEmail.Trim().ToLowerInvariant();
        Country = country.Trim();
    }

    /// <summary>Asigna un plan con sus condiciones. Al cambiar de plan se olvida el cupo propio: rige el del plan nuevo.</summary>
    public void AssignPlan(Plan plan, Subscription terms)
    {
        if (PlanKey is not null && PlanKey != plan.Key && ReadTechnicalPreferences() is { InvitationUserLimit: not null } settings)
            SetTechnicalPreferences(settings with { InvitationUserLimit = null });
        (PlanKey, Plan, Subscription) = (plan.Key, plan, terms);
    }

    public void SetOwnerContact(string contactName, string contactEmail)
    {
        ContactName = contactName.Trim();
        ContactEmail = contactEmail.Trim().ToLowerInvariant();
    }

    public void SetProfile(string? taxId, string? city, string? phone, string logoInitials, string logoBackground)
    {
        TaxId = taxId;
        City = city;
        Phone = phone;
        LogoInitials = logoInitials;
        LogoBackground = logoBackground;
    }

    public Result SetCardSurcharge(decimal percent)
    {
        if (percent is < 0 or > 100)
            return Error.Validation("company.card_surcharge_invalid", "El recargo por tarjeta debe estar entre 0 % y 100 %.");
        CardSurchargePercent = percent;
        return Result.Success();
    }

    public Result SetMonthlyGoal(decimal? amount)
    {
        if (amount is { } value && (value <= 0 || value > 999_999_999.99m || decimal.Round(value, 2) != value))
            return Error.Validation("company.monthly_goal", "Ingresa una meta mayor que cero con hasta dos decimales.");
        MetaMensual = amount;
        return Result.Success();
    }

    public static Error WithoutPlan => Error.Conflict("company.without_plan", "Asígnale un plan antes de activarla.");

    /// <param name="today">Día en Ecuador: si tiene una prueba, empieza a contar aquí.</param>
    public Result Activate(DateOnly today)
    {
        if (Status == CompanyStatus.Archived) return Error.Conflict("company.archived", "Restaura la empresa antes de activarla.");
        if (Status == CompanyStatus.Active)
            return Error.Conflict("company.already_active", "El espacio ya está activo.");
        if (Subscription is null) return WithoutPlan;
        Subscription = Subscription.StartingOn(today);
        Status = CompanyStatus.Active;
        StatusReason = null;
        return Result.Success();
    }

    public Result Suspend(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return Error.Validation("company.suspend_reason_required", "Escribe el motivo de la suspensión.");
        if (Status == CompanyStatus.Archived) return Error.Conflict("company.archived", "La empresa está archivada.");
        if (Status == CompanyStatus.Suspended)
            return Error.Conflict("company.already_suspended", "El espacio ya está suspendido.");
        Status = CompanyStatus.Suspended;
        StatusReason = reason.Trim();
        return Result.Success();
    }

    public Result Reactivate(string? note)
    {
        if (string.IsNullOrWhiteSpace(note))
            return Error.Validation("company.reactivate_reason_required", "Escribe el motivo de la reactivación.");
        if (Status != CompanyStatus.Suspended)
            return Error.Conflict("company.not_suspended", "Solo se puede volver a activar un espacio suspendido.");
        if (Subscription is null) return WithoutPlan;
        Status = CompanyStatus.Active;
        StatusReason = note.Trim();
        return Result.Success();
    }

    public void Archive(string reason)
    {
        Status = CompanyStatus.Archived;
        StatusReason = reason;
    }

    public void RestoreArchive()
    {
        Status = CompanyStatus.Suspended;
        StatusReason = "Restaurada desde el archivo. Requiere reactivación.";
    }

    private static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var initials = parts.Length >= 2 ? string.Concat(parts[0][0], parts[1][0]) : name.Length >= 2 ? name[..2] : name;
        return initials.ToUpperInvariant();
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphanumeric();
}
