using System.Globalization;
using System.Text;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Catalog;
using Nexo.Domain.Common;
using Nexo.Domain.Customers;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;

namespace Nexo.Application.Settings;

public sealed record ModuleOption(Module Module, string Label, string Description, bool Enabled, bool Core, bool InPlan);

public sealed record ServiceTicketDto(string Title, string ImportantNotes, string? Footer, bool ShowLogo, bool ShowSignatures, bool ShowPrices, int Copies);

public sealed record CompanySettingsDto(
    string Name, string LegalName, string? TaxId, string? Address, string? City, string? Phone, string ContactEmail, DateOnly? FoundedOn,
    string LogoInitials, string LogoBackground, string? LogoDataUrl, decimal CardSurchargePercent, IReadOnlyList<ModuleOption> Modules,
    DataSource CustomerSource, DataSource ProductSource, ServiceTicketDto ServiceTicket, int Customers, int Products, TechnicalPreferences Technical);

public sealed record GetCompanySettingsQuery;

/// <summary>Datos de la empresa para documentos impresos (cualquier colaborador puede leerlos).</summary>
public sealed record PrintProfile(string Name, string LegalName, string? TaxId, string? Address, string? City, string? Phone, string ContactEmail,
    string LogoInitials, string LogoBackground, string? LogoDataUrl, ServiceTicketDto ServiceTicket, TechnicalPreferences Technical);

public sealed record GetPrintProfileQuery;

public sealed record SetTechnicalSettingsCommand(SetServiceTicketCommand Ticket, TechnicalPreferences Technical);

internal sealed class SetTechnicalSettingsValidator : AbstractValidator<SetTechnicalSettingsCommand>
{
    public SetTechnicalSettingsValidator()
    {
        RuleFor(x => x.Ticket).NotNull().SetValidator(new SetServiceTicketValidator());
        RuleFor(x => x.Technical).NotNull();
        When(x => x.Technical is not null, () =>
        {
            RuleFor(x => x.Technical.ServiceVat).InclusiveBetween(0m, 100m);
            RuleFor(x => x.Technical.GeneralReviewFee).InclusiveBetween(0m, 999999.99m);
            RuleFor(x => x.Technical.DeviceFees).NotNull().Must(fees => fees is { Count: <= 50 });
            RuleForEach(x => x.Technical.DeviceFees).NotNull().ChildRules(fee =>
            {
                fee.RuleFor(x => x.DeviceType).NotEmpty().MaximumLength(60);
                fee.RuleFor(x => x.Amount).InclusiveBetween(0m, 999999.99m);
            });
            RuleFor(x => x.Technical.TicketLogo).MaximumLength(410000);
        });
    }
}

internal sealed class SetTechnicalSettingsHandler(IAppDbContext db, ITenantContext tenant)
    : IHandler<SetTechnicalSettingsCommand, PrintProfile>
{
    public async Task<Result<PrintProfile>> Handle(SetTechnicalSettingsCommand c, CancellationToken ct)
    {
        var found = await SettingsShared.CompanyAsync(db, tenant, ct);
        if (found.IsFailure) return found.Error!;
        var fees = c.Technical.DeviceFees.Select(f => new ReviewFee(f.DeviceType.Trim(), Math.Round(f.Amount, 2))).ToList();
        if (fees.Select(f => f.DeviceType).Distinct(StringComparer.OrdinalIgnoreCase).Count() != fees.Count)
            return Error.Validation("review.duplicate_type", "Cada tipo de equipo debe aparecer una sola vez.");

        if (c.Technical.TicketLogo is { } logo)
        {
            var match = System.Text.RegularExpressions.Regex.Match(logo, "^data:(image/(?:png|jpeg|webp));base64,([A-Za-z0-9+/=]+)$");
            if (!match.Success) return Error.Validation("ticket.logo_format", "Sube un logo PNG, JPG o WebP.");
            byte[] bytes;
            try { bytes = Convert.FromBase64String(match.Groups[2].Value); }
            catch (FormatException) { return Error.Validation("ticket.logo_format", "No pudimos leer el logo."); }
            if (bytes.Length > Company.MaxLogoBytes || !SetCompanyLogoHandler.LooksLike(bytes, match.Groups[1].Value))
                return Error.Validation("ticket.logo_invalid", "El logo debe ser una imagen válida de hasta 300 KB.");
        }

        var company = found.Value;
        var ticket = c.Ticket;
        var saved = company.SetServiceTicket(ticket.Title, ticket.ImportantNotes, ticket.Footer, ticket.ShowLogo, ticket.ShowSignatures, ticket.ShowPrices, ticket.Copies);
        if (saved.IsFailure) return saved.Error!;
        var current = company.ReadTechnicalPreferences();
        if (c.Technical.WorkshopFocus is not (null or "General" or "Mobile" or "Computing"))
            return Error.Validation("technical.workshop_focus", "Elige un enfoque de taller válido.");
        company.SetTechnicalPreferences(current with
        {
            ServiceVat = c.Technical.ServiceVat is { } vat ? Math.Round(vat, 2) : current.ServiceVat,
            GeneralReviewFee = c.Technical.GeneralReviewFee is { } general ? Math.Round(general, 2) : null,
            DeviceFees = fees, TicketLogo = c.Technical.TicketLogo,
            WorkshopFocus = c.Technical.WorkshopFocus ?? current.WorkshopFocus,
        });
        await db.SaveChangesAsync(ct);
        return SettingsShared.Print(company);
    }
}

public sealed record SetPickupReminderCommand(string Subject, string Body);

internal sealed class SetPickupReminderValidator : AbstractValidator<SetPickupReminderCommand>
{
    public SetPickupReminderValidator()
    {
        RuleFor(x => x.Subject).NotEmpty().MaximumLength(140).Matches("^[^\r\n]+$");
        RuleFor(x => x.Body).NotEmpty().MaximumLength(1500);
    }
}

internal sealed class SetPickupReminderHandler(IAppDbContext db, ITenantContext tenant)
    : IHandler<SetPickupReminderCommand, PrintProfile>
{
    public async Task<Result<PrintProfile>> Handle(SetPickupReminderCommand c, CancellationToken ct)
    {
        var found = await SettingsShared.CompanyAsync(db, tenant, ct);
        if (found.IsFailure) return found.Error!;
        var company = found.Value;
        company.SetTechnicalPreferences(company.ReadTechnicalPreferences() with { Reminder = new(c.Subject.Trim(), c.Body.Trim()) });
        await db.SaveChangesAsync(ct);
        return SettingsShared.Print(company);
    }
}

public sealed record SetServicePaymentsCommand(IReadOnlyList<string> Methods);

internal sealed class SetServicePaymentsHandler(IAppDbContext db, ITenantContext tenant)
    : IHandler<SetServicePaymentsCommand, PrintProfile>
{
    public async Task<Result<PrintProfile>> Handle(SetServicePaymentsCommand c, CancellationToken ct)
    {
        if (c.Methods is not { Count: > 0 } || c.Methods.Any(method => !TechnicalPreferences.SupportedPaymentMethods.Contains(method)))
            return Error.Validation("payment.methods", "Selecciona al menos una forma de pago válida.");
        var found = await SettingsShared.CompanyAsync(db, tenant, ct);
        if (found.IsFailure) return found.Error!;
        var company = found.Value;
        var preferences = company.ReadTechnicalPreferences();
        var methods = c.Methods.Distinct().ToList();
        if (preferences.PaymentMethods?.Contains("Crédito") == true) methods.Add("Crédito");
        company.SetTechnicalPreferences(preferences with { PaymentMethods = methods });
        await db.SaveChangesAsync(ct);
        return SettingsShared.Print(company);
    }
}

public sealed record UpdateCompanyIdentityCommand(
    string Name, string? LegalName, string? TaxId, string? Address, string? City, string? Phone, string ContactEmail, DateOnly? FoundedOn,
    string LogoInitials, string LogoBackground, decimal CardSurchargePercent);

/// <summary>Logo como data URL («data:image/png;base64,...»), de hasta 300 KB.</summary>
public sealed record SetCompanyLogoCommand(string DataUrl);

public sealed record RemoveCompanyLogoCommand;

public sealed record SetCompanyModulesCommand(IReadOnlyList<Module> Enabled);

public sealed record SetDataSourcesCommand(DataSource Customers, DataSource Products);

public sealed record SetServiceTicketCommand(string Title, string ImportantNotes, string? Footer, bool ShowLogo, bool ShowSignatures, bool ShowPrices, int Copies);

public sealed record ImportRowError(int Row, string Message);

public sealed record ImportResult(int Created, int Updated, IReadOnlyList<ImportRowError> Errors);

/// <summary>Importa un CSV (separado por coma o punto y coma, con encabezados) exportado desde Excel u otro sistema.</summary>
public sealed record ImportCustomersCommand(string Csv)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CreateOnly { get; init; }
}

public sealed record ImportProductsCommand(string Csv);

public static class ModuleCatalog
{
    public static readonly IReadOnlyList<(Module Module, string Label, string Description)> All =
    [
        (Module.Home, "Inicio", "Resumen y alertas de cada persona"),
        (Module.Calendar, "Calendario", "Reuniones, feriados y agenda del equipo"),
        (Module.Service, "Servicio técnico", "Recepción de equipos, órdenes y entregas"),
        (Module.Customers, "Clientes", "Directorio, segmentos y seguimientos"),
        (Module.Inventory, "Inventario y stock", "Catálogo, ubicaciones, existencias y movimientos"),
        (Module.Tools, "Herramientas", "Préstamo y mantenimiento de herramientas"),
        (Module.Purchases, "Compras", "Proveedores, órdenes de compra y recepciones"),
        (Module.CustomerOrders, "Pedidos de clientes", "Reservas y abonos de pedidos"),
        (Module.Sales, "Ventas", "Facturación, cobros y entregas"),
        (Module.Visits, "Visitas", "Agenda de visitas y vista del celular"),
        (Module.Reports, "Reportes", "Indicadores y comparativos"),
        (Module.Team, "Equipo y permisos", "Usuarios, roles e invitaciones"),
        (Module.Settings, "Configuración", "Datos de la empresa y opciones"),
    ];
}

internal static class SettingsShared
{
    public static string? LogoDataUrl(Company c) =>
        c.LogoImage is { Length: > 0 } bytes && c.LogoContentType is { } type ? $"data:{type};base64,{Convert.ToBase64String(bytes)}" : null;

    public static PrintProfile Print(Company c)
    {
        var technical = c.ReadTechnicalPreferences();
        return new PrintProfile(c.Name, c.LegalName, c.TaxId, c.Address, c.City, c.Phone, c.ContactEmail, c.LogoInitials, c.LogoBackground,
            LogoDataUrl(c), Ticket(c), technical with { Reminder = technical.EffectiveReminder(), PaymentMethods = technical.EffectivePaymentMethods(), MemberPermissionOverrides = null });
    }

    public static ServiceTicketDto Ticket(Company c) =>
        new(c.ServiceTicket.Title, c.ServiceTicket.ImportantNotes, c.ServiceTicket.Footer, c.ServiceTicket.ShowLogo, c.ServiceTicket.ShowSignatures,
            c.ServiceTicket.ShowPrices, c.ServiceTicket.Copies);

    public static async Task<Result<Company>> CompanyAsync(IAppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } id) return Guard.NoCompany;
        var company = await db.Companies.FirstOrDefaultAsync(c => c.Id == id, ct);
        return company is null ? Guard.NoCompany : company;
    }

    public static async Task<CompanySettingsDto> ToDtoAsync(IAppDbContext db, Company c, CancellationToken ct) =>
        new(c.Name, c.LegalName, c.TaxId, c.Address, c.City, c.Phone, c.ContactEmail, c.FoundedOn, c.LogoInitials, c.LogoBackground, LogoDataUrl(c),
            c.CardSurchargePercent,
            [.. ModuleCatalog.All.Select(m => new ModuleOption(m.Module, m.Label, m.Description, c.UsesModule(m.Module), Company.CoreModules.Contains(m.Module), c.InPlan(m.Module)))],
            c.CustomerSource, c.ProductSource, Ticket(c), await db.Customers.CountAsync(ct), await db.Products.CountAsync(ct), Print(c).Technical);

    /// <summary>Lee un CSV sencillo: detecta «;» o «,», respeta comillas y devuelve las filas como diccionarios por encabezado normalizado.</summary>
    public static List<Dictionary<string, string>> ParseCsv(string csv)
    {
        var lines = csv.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        if (lines.Count == 0) return [];
        var separator = lines[0].Count(ch => ch == ';') > lines[0].Count(ch => ch == ',') ? ';' : ',';
        var headers = Split(lines[0].TrimStart('﻿'), separator).Select(Normalize).ToList();
        return [.. lines.Skip(1).Select(line =>
        {
            var cells = Split(line, separator);
            var row = new Dictionary<string, string>();
            for (var i = 0; i < headers.Count; i++) row[headers[i]] = i < cells.Count ? cells[i].Trim() : "";
            return row;
        })];
    }

    private static List<string> Split(string line, char separator)
    {
        var cells = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else quoted = !quoted;
            }
            else if (ch == separator && !quoted) { cells.Add(current.ToString()); current.Clear(); }
            else current.Append(ch);
        }
        cells.Add(current.ToString());
        return cells;
    }

    /// <summary>«Identificación», «identificacion» e «IDENTIFICACIÓN» se tratan igual.</summary>
    public static string Normalize(string header)
    {
        var decomposed = header.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var plain = new string([.. decomposed.Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)]);
        return plain.Replace(' ', '_');
    }

    public static string Get(Dictionary<string, string> row, params string[] names) =>
        names.Select(n => row.GetValueOrDefault(n)).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";

    public static decimal? Money(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var clean = value.Replace("$", "").Replace(" ", "");
        // Admite «1.234,56» y «1,234.56»: el último separador es el decimal.
        var lastComma = clean.LastIndexOf(',');
        var lastDot = clean.LastIndexOf('.');
        clean = lastComma > lastDot ? clean.Replace(".", "").Replace(',', '.') : clean.Replace(",", "");
        return decimal.TryParse(clean, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;
    }
}

internal sealed class GetCompanySettingsHandler(IAppDbContext db, ITenantContext tenant) : IHandler<GetCompanySettingsQuery, CompanySettingsDto>
{
    public async Task<Result<CompanySettingsDto>> Handle(GetCompanySettingsQuery q, CancellationToken ct)
    {
        var company = await SettingsShared.CompanyAsync(db, tenant, ct);
        if (company.IsFailure) return company.Error!;
        return await SettingsShared.ToDtoAsync(db, company.Value, ct);
    }
}

internal sealed class GetPrintProfileHandler(IAppDbContext db, ITenantContext tenant) : IHandler<GetPrintProfileQuery, PrintProfile>
{
    public async Task<Result<PrintProfile>> Handle(GetPrintProfileQuery q, CancellationToken ct)
    {
        var found = await SettingsShared.CompanyAsync(db, tenant, ct);
        if (found.IsFailure) return found.Error!;
        return SettingsShared.Print(found.Value);
    }
}

internal sealed class UpdateCompanyIdentityValidator : AbstractValidator<UpdateCompanyIdentityCommand>
{
    public UpdateCompanyIdentityValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Escribe el nombre comercial.").MaximumLength(120);
        RuleFor(x => x.LegalName).MaximumLength(160);
        RuleFor(x => x.TaxId).Matches("^[0-9]{13}$").When(x => !string.IsNullOrWhiteSpace(x.TaxId)).WithMessage("El RUC tiene 13 dígitos.");
        RuleFor(x => x.ContactEmail).NotEmpty().EmailAddress().WithMessage("Escribe un correo de contacto válido.");
        RuleFor(x => x.Address).MaximumLength(200);
        RuleFor(x => x.City).MaximumLength(80);
        RuleFor(x => x.Phone).MaximumLength(40);
        RuleFor(x => x.LogoInitials).NotEmpty().MaximumLength(3).WithMessage("Usa de 1 a 3 letras para las iniciales.");
        RuleFor(x => x.LogoBackground).Matches("^#[0-9A-Fa-f]{6}$").WithMessage("Elige un color válido.");
        RuleFor(x => x.CardSurchargePercent).InclusiveBetween(0, 30).WithMessage("El recargo con tarjeta debe estar entre 0 % y 30 %.");
        RuleFor(x => x.FoundedOn).Must(d => d is null || d.Value <= DateOnly.FromDateTime(DateTime.Today)).WithMessage("La fecha de fundación no puede ser futura.");
    }
}

internal sealed class UpdateCompanyIdentityHandler(IAppDbContext db, ITenantContext tenant) : IHandler<UpdateCompanyIdentityCommand, CompanySettingsDto>
{
    public async Task<Result<CompanySettingsDto>> Handle(UpdateCompanyIdentityCommand c, CancellationToken ct)
    {
        var found = await SettingsShared.CompanyAsync(db, tenant, ct);
        if (found.IsFailure) return found.Error!;
        var company = found.Value;
        var updated = company.UpdateIdentity(c.Name, c.LegalName ?? c.Name, c.TaxId, c.Address, c.City, c.Phone, c.ContactEmail, c.FoundedOn,
            c.LogoInitials, c.LogoBackground);
        if (updated.IsFailure) return updated.Error!;
        var surcharge = company.SetCardSurcharge(c.CardSurchargePercent);
        if (surcharge.IsFailure) return surcharge.Error!;
        await db.SaveChangesAsync(ct);
        return await SettingsShared.ToDtoAsync(db, company, ct);
    }
}

internal sealed class SetCompanyLogoHandler(IAppDbContext db, ITenantContext tenant) : IHandler<SetCompanyLogoCommand, CompanySettingsDto>
{
    public async Task<Result<CompanySettingsDto>> Handle(SetCompanyLogoCommand c, CancellationToken ct)
    {
        var found = await SettingsShared.CompanyAsync(db, tenant, ct);
        if (found.IsFailure) return found.Error!;
        var match = System.Text.RegularExpressions.Regex.Match(c.DataUrl ?? "", "^data:(image/(?:png|jpeg|webp));base64,([A-Za-z0-9+/=]+)$");
        if (!match.Success) return Error.Validation("company.logo_format", "Sube una imagen PNG, JPG o WebP.");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(match.Groups[2].Value); }
        catch (FormatException) { return Error.Validation("company.logo_format", "No pudimos leer la imagen."); }
        if (!LooksLike(bytes, match.Groups[1].Value)) return Error.Validation("company.logo_format", "El archivo no es una imagen válida.");
        var set = found.Value.SetLogo(bytes, match.Groups[1].Value);
        if (set.IsFailure) return set.Error!;
        await db.SaveChangesAsync(ct);
        return await SettingsShared.ToDtoAsync(db, found.Value, ct);
    }

    /// <summary>Comprueba la firma del archivo para no aceptar otra cosa disfrazada de imagen.</summary>
    internal static bool LooksLike(byte[] b, string type) => type switch
    {
        "image/png" => b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47,
        "image/jpeg" => b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF,
        "image/webp" => b.Length > 12 && Encoding.ASCII.GetString(b, 0, 4) == "RIFF" && Encoding.ASCII.GetString(b, 8, 4) == "WEBP",
        _ => false,
    };
}

internal sealed class RemoveCompanyLogoHandler(IAppDbContext db, ITenantContext tenant) : IHandler<RemoveCompanyLogoCommand, CompanySettingsDto>
{
    public async Task<Result<CompanySettingsDto>> Handle(RemoveCompanyLogoCommand c, CancellationToken ct)
    {
        var found = await SettingsShared.CompanyAsync(db, tenant, ct);
        if (found.IsFailure) return found.Error!;
        found.Value.RemoveLogo();
        await db.SaveChangesAsync(ct);
        return await SettingsShared.ToDtoAsync(db, found.Value, ct);
    }
}

internal sealed class SetCompanyModulesHandler(IAppDbContext db, ITenantContext tenant, ICompanyModuleCache cache) : IHandler<SetCompanyModulesCommand, CompanySettingsDto>
{
    public async Task<Result<CompanySettingsDto>> Handle(SetCompanyModulesCommand c, CancellationToken ct)
    {
        var found = await SettingsShared.CompanyAsync(db, tenant, ct);
        if (found.IsFailure) return found.Error!;
        var enabled = c.Enabled.ToHashSet();
        // Pedidos y Ventas reservan y descuentan stock: sin Inventario no tienen de dónde hacerlo.
        if ((enabled.Contains(Module.Sales) || enabled.Contains(Module.CustomerOrders) || enabled.Contains(Module.Purchases)) && !enabled.Contains(Module.Inventory) &&
            found.Value.InPlan(Module.Inventory))
            return Error.Validation("company.modules_inventory", "Compras, pedidos y ventas necesitan el módulo de Inventario.");
        found.Value.SetModules(enabled);
        await db.SaveChangesAsync(ct);
        cache.Forget(found.Value.Id);
        return await SettingsShared.ToDtoAsync(db, found.Value, ct);
    }
}

internal sealed class SetDataSourcesHandler(IAppDbContext db, ITenantContext tenant) : IHandler<SetDataSourcesCommand, CompanySettingsDto>
{
    public async Task<Result<CompanySettingsDto>> Handle(SetDataSourcesCommand c, CancellationToken ct)
    {
        var found = await SettingsShared.CompanyAsync(db, tenant, ct);
        if (found.IsFailure) return found.Error!;
        found.Value.SetDataSources(c.Customers, c.Products);
        await db.SaveChangesAsync(ct);
        return await SettingsShared.ToDtoAsync(db, found.Value, ct);
    }
}

internal sealed class SetServiceTicketValidator : AbstractValidator<SetServiceTicketCommand>
{
    public SetServiceTicketValidator()
    {
        RuleFor(x => x.Title).NotEmpty().WithMessage("Escribe el título del comprobante.").MaximumLength(120);
        RuleFor(x => x.ImportantNotes).MaximumLength(2000);
        RuleFor(x => x.Footer).MaximumLength(500);
    }
}

internal sealed class SetServiceTicketHandler(IAppDbContext db, ITenantContext tenant) : IHandler<SetServiceTicketCommand, CompanySettingsDto>
{
    public async Task<Result<CompanySettingsDto>> Handle(SetServiceTicketCommand c, CancellationToken ct)
    {
        var found = await SettingsShared.CompanyAsync(db, tenant, ct);
        if (found.IsFailure) return found.Error!;
        var set = found.Value.SetServiceTicket(c.Title, c.ImportantNotes, c.Footer, c.ShowLogo, c.ShowSignatures, c.ShowPrices, c.Copies);
        if (set.IsFailure) return set.Error!;
        await db.SaveChangesAsync(ct);
        return await SettingsShared.ToDtoAsync(db, found.Value, ct);
    }
}

internal sealed class ImportValidator : AbstractValidator<ImportCustomersCommand>
{
    public ImportValidator() => RuleFor(x => x.Csv).NotEmpty().WithMessage("El archivo está vacío.").MaximumLength(2_000_000).WithMessage("El archivo supera 2 MB.");
}

internal sealed class ImportProductsValidator : AbstractValidator<ImportProductsCommand>
{
    public ImportProductsValidator() => RuleFor(x => x.Csv).NotEmpty().WithMessage("El archivo está vacío.").MaximumLength(2_000_000).WithMessage("El archivo supera 2 MB.");
}

/// <summary>
/// Clientes por CSV. Columnas: nombre, identificacion (cédula o RUC), tipo (natural o juridica), ciudad, direccion, telefono, correo, contacto.
/// Si la identificación ya existe, se actualizan sus datos de contacto.
/// </summary>
internal sealed class ImportCustomersHandler(IAppDbContext db, ITenantContext tenant) : IHandler<ImportCustomersCommand, ImportResult>
{
    public async Task<Result<ImportResult>> Handle(ImportCustomersCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var rows = SettingsShared.ParseCsv(c.Csv);
        if (rows.Count == 0) return Error.Validation("import.empty", "El archivo no tiene filas con datos.");
        if (rows.Count > 5000) return Error.Validation("import.too_many", "Importa hasta 5.000 filas a la vez.");
        var existing = await db.Customers.Where(x => x.IdNumber != CustomerIdentification.FinalNumber && x.IdNumber != "").ToDictionaryAsync(x => x.IdNumber, ct);
        int created = 0, updated = 0;
        var errors = new List<ImportRowError>();
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var name = SettingsShared.Get(row, "nombre", "razon_social", "cliente");
            var id = new string([.. SettingsShared.Get(row, "identificacion", "cedula", "ruc", "cedula_o_ruc").Where(char.IsDigit)]);
            if (name.Length == 0) { errors.Add(new ImportRowError(i + 2, "Falta el nombre.")); continue; }
            if (!CustomerIdentification.ValidLocal(id)) { errors.Add(new ImportRowError(i + 2, $"Revisa la identificación de «{name}».")); continue; }
            var type = SettingsShared.Normalize(SettingsShared.Get(row, "tipo", "tipo_de_persona")).StartsWith('j') || id.Length == 13 && id[2] is '6' or '9'
                ? PersonType.Legal : PersonType.Natural;
            if (c.CreateOnly && (name.Length > 160 ||
                SettingsShared.Get(row, "ciudad").Length > 80 ||
                SettingsShared.Get(row, "direccion").Length > 250 ||
                SettingsShared.Get(row, "telefono", "celular").Length > 40 ||
                SettingsShared.Get(row, "correo", "email", "correo_electronico").Length > 256 ||
                SettingsShared.Get(row, "contacto").Length > 120))
            {
                errors.Add(new ImportRowError(i + 2, "Uno de los campos supera la longitud admitida."));
                continue;
            }
            string? Opt(params string[] names) => SettingsShared.Get(row, names) is { Length: > 0 } v ? v : null;
            var email = Opt("correo", "email", "correo_electronico");
            if (email is not null && !email.Contains('@')) { errors.Add(new ImportRowError(i + 2, $"El correo de «{name}» no es válido.")); continue; }
            if (existing.TryGetValue(id, out var customer))
            {
                if (c.CreateOnly)
                {
                    errors.Add(new ImportRowError(i + 2, "Ya existe un cliente con esta identificación. Se conservó su ficha."));
                    continue;
                }
                customer.UpdateContact(name, id, Opt("ciudad"), Opt("direccion"), Opt("telefono", "celular"), email, Opt("contacto"));
                updated++;
            }
            else
            {
                customer = Customer.Create(name, id, type, Opt("ciudad"), Opt("direccion"), Opt("telefono", "celular"), email, Opt("contacto"));
                db.Customers.Add(customer);
                if (id != CustomerIdentification.FinalNumber) existing[id] = customer;
                created++;
            }
        }
        await db.SaveChangesAsync(ct);
        return new ImportResult(created, updated, errors);
    }
}

/// <summary>
/// Productos por CSV. Columnas: codigo, nombre, categoria, proveedor, costo, precio (contado), precio_tarjeta (opcional), stock_minimo,
/// serie (si/no). Si el código ya existe, se actualiza.
/// </summary>
internal sealed class ImportProductsHandler(IAppDbContext db, ITenantContext tenant) : IHandler<ImportProductsCommand, ImportResult>
{
    public async Task<Result<ImportResult>> Handle(ImportProductsCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var rows = SettingsShared.ParseCsv(c.Csv);
        if (rows.Count == 0) return Error.Validation("import.empty", "El archivo no tiene filas con datos.");
        if (rows.Count > 5000) return Error.Validation("import.too_many", "Importa hasta 5.000 filas a la vez.");
        var existing = await db.Products.ToDictionaryAsync(p => p.Code, ct);
        int created = 0, updated = 0;
        var errors = new List<ImportRowError>();
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var code = SettingsShared.Get(row, "codigo", "sku").Trim().ToUpperInvariant();
            var name = SettingsShared.Get(row, "nombre", "producto", "descripcion");
            if (code.Length == 0 || name.Length == 0) { errors.Add(new ImportRowError(i + 2, "Faltan el código o el nombre.")); continue; }
            var cost = SettingsShared.Money(SettingsShared.Get(row, "costo"));
            var price = SettingsShared.Money(SettingsShared.Get(row, "precio", "precio_contado", "pvp"));
            if (cost is null or < 0 || price is null or < 0) { errors.Add(new ImportRowError(i + 2, $"Revisa el costo y el precio de {code}.")); continue; }
            var card = SettingsShared.Money(SettingsShared.Get(row, "precio_tarjeta"));
            var min = int.TryParse(SettingsShared.Get(row, "stock_minimo", "minimo"), out var m) ? Math.Max(0, m) : 0;
            var serial = SettingsShared.Normalize(SettingsShared.Get(row, "serie", "controla_serie")) is "si" or "s" or "true" or "1" or "x";
            var category = SettingsShared.Get(row, "categoria") is { Length: > 0 } cat ? cat : "General";
            var supplier = SettingsShared.Get(row, "proveedor") is { Length: > 0 } sup ? sup : "Sin proveedor";
            if (existing.TryGetValue(code, out var product))
            {
                product.Update(code, name, category, supplier, cost.Value, price.Value, card, serial, min);
                updated++;
            }
            else
            {
                product = Product.Create(code, name, category, supplier, cost.Value, price.Value, card, serial, min, ProductSource.Excel);
                db.Products.Add(product);
                existing[code] = product;
                created++;
            }
        }
        await db.SaveChangesAsync(ct);
        return new ImportResult(created, updated, errors);
    }
}
