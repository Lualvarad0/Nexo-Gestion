using System.Text.Json;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;

namespace Nexo.Domain.Platform;

/// <summary>De dónde vienen los clientes o los productos de la empresa.</summary>
public enum DataSource
{
    /// <summary>Se registran uno por uno en Nexo Gestión.</summary>
    Manual,
    /// <summary>Se cargan desde un archivo CSV (exportado de Excel o de otro sistema) y luego se mantienen en Nexo.</summary>
    FileImport,
}

/// <summary>Opciones del comprobante imprimible de servicio técnico.</summary>
public sealed class ServiceTicketSettings
{
    public const string DefaultTitle = "Orden de servicio técnico";

    public const string DefaultNotes =
        "El cliente declara que el equipo se entrega en las condiciones descritas. La empresa no se responsabiliza por la información " +
        "almacenada; respalde sus datos antes de entregar el equipo. Los equipos no retirados en 90 días después de notificados se " +
        "considerarán abandonados.";

    public string Title { get; set; } = DefaultTitle;
    public string ImportantNotes { get; set; } = DefaultNotes;
    public string? Footer { get; set; }
    public bool ShowLogo { get; set; } = true;
    public bool ShowSignatures { get; set; } = true;
    public bool ShowPrices { get; set; } = true;

    /// <summary>Copias por hoja: 1 (solo cliente) o 2 (cliente y empresa).</summary>
    public int Copies { get; set; } = 2;
}

public sealed record ReviewFee(string DeviceType, decimal Amount);

public sealed record PickupReminder(string Subject, string Body)
{
    public static PickupReminder Default { get; } = new("Tu equipo está listo para retirar",
        "Hola, {cliente}.\n\nTu equipo {equipo}, de la orden {orden}, ya está listo para retirar en {empresa}.\n\nSi necesitas coordinar la entrega, escríbenos. ¡Te esperamos!");
}

public sealed record BranchContact(string Phone, string Manager);
public sealed record CompanyDetails(string WhatsApp, string Website, string Hours, Guid MainBranch,
    Dictionary<Guid, BranchContact> Contacts);

public sealed record WorkshopRules(string Prefix = "ST-", int Next = 1001, int AbandonmentDays = 90,
    decimal StorageFee = 0, decimal? RepairLimit = null, decimal MinimumDeposit = 0, bool? ChargeDiagnosis = null, decimal DiagnosisFee = 0);

/// <summary>Tamaños del comprobante imprimible.</summary>
public static class ReceiptFormats
{
    public const string A5 = "a5";
    public const string A4 = "a4";
    public const string Ticket = "ticket80";
    public static readonly IReadOnlyList<string> All = [A5, A4, Ticket];
}

public sealed record TechnicalPreferences(decimal? GeneralReviewFee, IReadOnlyList<ReviewFee> DeviceFees, string? TicketLogo,
    PickupReminder? Reminder = null, IReadOnlyList<string>? PaymentMethods = null,
    int DefaultDeliveryDays = 3, string ServiceTerms = "", int BoardAmberDays = 3, int BoardRedDays = 7, int WarrantyDays = 90, bool RepairWithoutApproval = false, bool BoardNotifyByEmail = false, System.Collections.Generic.Dictionary<string, Nexo.Domain.Visits.VisitChecklist>? FieldVisitChecklists = null, bool NotifyVisitDeparture = false, bool NotifyVisitReschedule = false, bool NotifyVisitReport = false, TimeOnly? OnSiteOpening = null, TimeOnly? OnSiteClosing = null, string? OnSiteTypesJson = null, string? WorkshopFocus = null, int? InvitationUserLimit = null, Dictionary<Guid, Dictionary<string, bool>>? MemberPermissionOverrides = null, BusinessActivity? Activity = null, decimal? ServiceVat = null, Dictionary<string, string>? OrderTemplates = null, bool NotifyVisitReminder = false, CompanyDetails? Details = null, WorkshopRules? Workshop = null, SalesRules? Sales = null, string? ReceiptFormat = null)
{
    public static TechnicalPreferences Empty { get; } = new(null, [], null);

    public static IReadOnlyList<string> SupportedPaymentMethods { get; } = ["Efectivo", "Transferencia", "Tarjeta", "Cheque"];
    public string EffectiveReceiptFormat() => ReceiptFormat ?? ReceiptFormats.A5;
    public PickupReminder EffectiveReminder() => Reminder ?? PickupReminder.Default;
    public IReadOnlyList<string> EffectivePaymentMethods() =>
        PaymentMethods?.Where(m => m != "Crédito").ToArray() ?? ["Efectivo", "Transferencia", "Tarjeta"];
    public IReadOnlyList<string> EffectiveSalesMethods() => Sales is null
        ? [.. EffectivePaymentMethods(), "Crédito"] : PaymentMethods ?? EffectivePaymentMethods();
    public Pricing PricePolicy(bool sale = false) =>
        new(ServiceVat ?? Pricing.Default.Rate, Sales?.Included ?? sale, Sales?.Rounding ?? "Centavos");
    public string[] PriceLists() => Sales?.Lists ?? ["General", "Mayorista", "Convenio empresas"];

    public decimal? FeeFor(string deviceType) =>
        Workshop?.ChargeDiagnosis is bool charge ? (charge ? Workshop.DiagnosisFee : 0m) :
        DeviceFees.FirstOrDefault(f => string.Equals(f.DeviceType, deviceType.Trim(), StringComparison.OrdinalIgnoreCase))?.Amount
        ?? GeneralReviewFee;
}

public sealed partial class Company
{
    /// <summary>Módulos que siempre están activos: sin ellos no se puede administrar la empresa.</summary>
    public static readonly IReadOnlySet<Module> CoreModules = new HashSet<Module> { Module.Home, Module.Calendar, Module.Team, Module.Settings };

    public const int MaxLogoBytes = 300 * 1024;

    private static readonly string[] LogoTypes = ["image/png", "image/jpeg", "image/webp"];

    public string? Address { get; private set; }

    /// <summary>Fecha de fundación: el aniversario aparece como celebración en el calendario.</summary>
    public DateOnly? FoundedOn { get; private set; }
    public byte[]? LogoImage { get; private set; }
    public string? LogoContentType { get; private set; }

    /// <summary>Módulos que la empresa decidió no usar (por ejemplo, una empresa que solo usa servicio técnico).</summary>
    public List<string> DisabledModules { get; private set; } = [];

    public string? TechnicalPreferencesJson { get; private set; }

    public int? EffectiveUserLimit() => ReadTechnicalPreferences().InvitationUserLimit ?? Plan?.MaxUsers;

    public TechnicalPreferences ReadTechnicalPreferences() => TechnicalPreferencesJson is { } json
        ? JsonSerializer.Deserialize<TechnicalPreferences>(json) ?? TechnicalPreferences.Empty
        : TechnicalPreferences.Empty;

    public void SetTimeZone(string zone) => TimeZone = zone;

    /// <summary>Valores con los que nace una empresa, tomados de la configuración de la plataforma.</summary>
    public void SetRegion(string zone, string currency) => (TimeZone, Currency) = (zone, currency);

    public void SetTechnicalPreferences(TechnicalPreferences preferences) =>
        TechnicalPreferencesJson = JsonSerializer.Serialize(preferences);

    public DataSource CustomerSource { get; private set; } = DataSource.Manual;
    public DataSource ProductSource { get; private set; } = DataSource.Manual;
    public ServiceTicketSettings ServiceTicket { get; private set; } = new();

    public bool UsesModule(Module module) => CoreModules.Contains(module) || InPlan(module) && !DisabledModules.Contains(module.ToString());

    /// <summary>Si su plan da acceso al módulo. Sin plan no hay tope: la empresa todavía no puede entrar.</summary>
    public bool InPlan(Module module) => Plan?.Includes(module) ?? true;

    /// <summary>Si un permiso «Módulo.Acción» le sirve: el rol lo da, pero el módulo puede estar apagado o fuera del plan.</summary>
    public bool Allows(string permission) => Enum.TryParse<Module>(permission.Split('.')[0], out var module) && UsesModule(module);

    public Result UpdateIdentity(string name, string legalName, string? taxId, string? address, string? city, string? phone, string contactEmail, DateOnly? foundedOn,
        string logoInitials, string logoBackground)
    {
        if (string.IsNullOrWhiteSpace(name)) return Error.Validation("company.name_required", "Escribe el nombre comercial.");
        Name = name.Trim();
        LegalName = string.IsNullOrWhiteSpace(legalName) ? Name : legalName.Trim();
        TaxId = Clean(taxId);
        Address = Clean(address);
        FoundedOn = foundedOn;
        City = Clean(city);
        Phone = Clean(phone);
        ContactEmail = contactEmail.Trim().ToLowerInvariant();
        LogoInitials = string.IsNullOrWhiteSpace(logoInitials) ? LogoInitials : logoInitials.Trim().ToUpperInvariant()[..Math.Min(3, logoInitials.Trim().Length)];
        LogoBackground = logoBackground;
        return Result.Success();
    }

    public Result SetLogo(byte[] image, string contentType)
    {
        if (!LogoTypes.Contains(contentType)) return Error.Validation("company.logo_type", "El logo debe ser PNG, JPG o WebP.");
        if (image.Length == 0 || image.Length > MaxLogoBytes) return Error.Validation("company.logo_size", "El logo debe pesar menos de 300 KB.");
        LogoImage = image;
        LogoContentType = contentType;
        return Result.Success();
    }

    public void RemoveLogo()
    {
        LogoImage = null;
        LogoContentType = null;
    }

    public Result SetModules(IEnumerable<Module> enabled)
    {
        var on = enabled.ToHashSet();
        // Lo que el plan no incluye no se puede elegir: conserva lo que la empresa tenía decidido para cuando cambie de plan.
        on.UnionWith(Enum.GetValues<Module>().Where(m => !InPlan(m) && !DisabledModules.Contains(m.ToString())));
        DisabledModules = [.. Enum.GetValues<Module>().Where(m => !CoreModules.Contains(m) && !on.Contains(m)).Select(m => m.ToString())];
        return Result.Success();
    }

    public void SetDataSources(DataSource customers, DataSource products)
    {
        CustomerSource = customers;
        ProductSource = products;
    }

    public Result SetServiceTicket(string title, string importantNotes, string? footer, bool showLogo, bool showSignatures, bool showPrices, int copies)
    {
        if (string.IsNullOrWhiteSpace(title)) return Error.Validation("ticket.title_required", "Escribe el título del comprobante.");
        if (copies is not (1 or 2)) return Error.Validation("ticket.copies", "Elige una o dos copias por hoja.");
        ServiceTicket = new ServiceTicketSettings
        {
            Title = title.Trim(),
            ImportantNotes = importantNotes.Trim(),
            Footer = Clean(footer),
            ShowLogo = showLogo,
            ShowSignatures = showSignatures,
            ShowPrices = showPrices,
            Copies = copies,
        };
        return Result.Success();
    }

    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}
