using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Application.Customers;
using Nexo.Domain.Common;
using Nexo.Domain.Customers;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;

namespace Nexo.Application.Service;

public sealed record IntakeFieldDto(string Clave, string Etiqueta, IntakeFieldKind Tipo, IntakeFieldFormat? Formato,
    string[] Opciones, string? Placeholder, string? Ayuda, bool Obligatorio);
public sealed record IntakeTypeDto(Guid Id, string Codigo, string Nombre, string Icono, string[] MarcasSugeridas,
    string[] Accesorios, string[] Danos, string[] ProblemasFrecuentes, string? PlaceholderModelo, IReadOnlyList<IntakeFieldDto> Campos);
public sealed record IntakeCatalog(IReadOnlyList<IntakeTypeDto> Tipos, int DiasEntregaPorDefecto, string Hoy,
    IReadOnlyList<PersonRef> Tecnicos, IReadOnlyList<string> FormasPago, decimal AbonoSugerido = 0, string FormatoComprobante = "a5");
public sealed record IntakeCustomer(Guid Id, string Nombre, string Identificacion, string? Telefono, int EnTaller);
public sealed record QuickOrder(string Codigo, string Trabajo, DateTimeOffset Fecha);
public sealed record QuickHistory(int Ingresos, QuickOrder? UltimaOrden, DateOnly? GarantiaVigenteHasta);
public sealed record IntakeUpload(Guid SolicitudId, Guid ClienteId, Guid TipoEquipoId, Guid TecnicoId, string Marca, string Modelo,
    string Serie, PowerAtIntake EnciendeAlRecibir, string[]? Accesorios, string[]? DanosVisibles, string? EstadoFisico,
    string FallaReportada, IntakePriority Prioridad, DateOnly FechaEntregaEstimada, decimal? ValorEstimado,
    decimal Abono, string? FormaPago, bool Cancelado, string? Observaciones, Dictionary<string, string?>? Campos,
    string[]? EtiquetasFotos);
public sealed record IntakeCreated(Guid Id, string Codigo, string ComprobanteUrl, string SeguimientoUrl);
public sealed record IntakeFile(byte[] Content, string Mime);
public sealed record IntakeImagePayload(byte[] Bytes, string Mime, int Width, int Height);
public sealed record IntakeFileInfo(Guid Id, string Etiqueta, int Orden, bool Firma, int TamanoBytes, string Url);
public sealed record IntakeDetail(PowerAtIntake EnciendeAlRecibir, IntakePriority Prioridad, string[] Accesorios,
    string[] DanosVisibles, DateOnly FechaEntregaEstimada, bool Cancelado, Dictionary<string, string> Campos,
    IReadOnlyList<IntakeFileInfo> Archivos);
public sealed record IntakeQuickCustomer(string Nombre, string Identificacion, string? Telefono);
public sealed record IntakeCompanySettings(int DiasEntregaPorDefecto, string CondicionesServicio);
public sealed record IntakeCatalogUpdate(string Codigo, string Nombre, string Icono, int Orden,
    string[]? MarcasSugeridas, string[]? Accesorios, string[]? Danos, string[]? ProblemasFrecuentes,
    string? PlaceholderModelo, IntakeFieldDto[]? Campos);
public interface IIntakeTransaction
{
    Task<T> RunAsync<T>(Guid company, Func<CancellationToken, Task<T>> action, CancellationToken ct);
}
public interface IIntakeCryptography
{
    string Encrypt(Guid company, Guid order, string field, string clear);
    string Decrypt(Guid company, Guid order, string field, string encrypted);
}
public interface IIntakeImages
{
    Result<IntakeImagePayload> Resize(byte[] content, bool signature = false);
}

public static class IntakeRules
{
    /// <summary>Una fecha de compra o de factura no puede ser futura; las demás fechas propias de la empresa van de 2000 a cinco años más.</summary>
    public static Error? CheckDate(EquipmentField field, string? value, DateOnly today)
    {
        if (field.Kind != IntakeFieldKind.Fecha || !DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return null;
        var purchase = field.Label.Contains("compra", StringComparison.OrdinalIgnoreCase) || field.Label.Contains("factura", StringComparison.OrdinalIgnoreCase);
        return DateRules.Check(purchase ? DateField.Purchase : DateField.Free, date, today);
    }

    public static bool ValidValue(EquipmentField field, string value)
    {
        if (value.Length > 500) return false;
        if (field.Kind == IntakeFieldKind.Seleccion && !EquipmentIntakeService.Strings(field.OptionsJson).Contains(value)) return false;
        if (field.Kind == IntakeFieldKind.Fecha && !DateOnly.TryParseExact(value, "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) return false;
        if (field.Kind == IntakeFieldKind.Numero && (!decimal.TryParse(value.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out _))) return false;
        return field.Format switch
        {
            IntakeFieldFormat.Mac => System.Text.RegularExpressions.Regex.IsMatch(value,
                @"\A[0-9a-f]{2}([:-])(?:[0-9a-f]{2}\1){4}[0-9a-f]{2}\z",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
            IntakeFieldFormat.Ipv4 => value.Split('.') is { Length: 4 } parts &&
                parts.All(part => part.Length is >= 1 and <= 3 && part.All(char.IsAsciiDigit) &&
                    byte.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _)) &&
                IPAddress.TryParse(value, out var address) && address.AddressFamily == AddressFamily.InterNetwork,
            IntakeFieldFormat.Imei => ValidImei(value),
            _ => true,
        };
    }

    public static bool ValidImei(string value)
    {
        if (value.Length != 15 || !value.All(char.IsAsciiDigit)) return false;
        var sum = value.Select((digit, index) =>
        {
            var weighted = (digit - '0') * (index % 2 == 0 ? 1 : 2);
            return weighted > 9 ? weighted - 9 : weighted;
        }).Sum();
        return sum % 10 == 0;
    }
}

public sealed class EquipmentIntakeService(IAppDbContext db, ISystemDbContext system, ITenantContext tenant,
    ICurrentUser user, IUserDirectory people, TimeProvider clock, IIntakeTransaction transactions, IIntakeCryptography crypto, IReceptionSignature receiverSignature, IFileStore store)
{
    private static readonly Error Missing = Error.NotFound("service.intake_missing", "No encontramos esa recepción.");
    private static readonly CompanyRole[] TechnicianRoles = [CompanyRole.Technician, CompanyRole.Supervisor];
    public static readonly string[] PhotoLabels = ["Frontal", "Etiqueta de serie", "Daños", "Trasera", "Otra"];

    internal static string[] Strings(string json) => JsonSerializer.Deserialize<string[]>(json) ?? [];
    private DateOnly Today(Company company) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(),
        TimeZoneInfo.FindSystemTimeZoneById(company.TimeZone)).DateTime);
    private IQueryable<EquipmentType> Types(Guid company) => db.EquipmentTypes.Where(t => t.Active && (t.CompanyId == null || t.CompanyId == company));
    private static IntakeTypeDto TypeRow(EquipmentType type, IEnumerable<EquipmentField> fields) =>
        new(type.Id, type.Code, type.Name, type.Icon, Strings(type.BrandsJson), Strings(type.AccessoriesJson),
            Strings(type.DamageJson), Strings(type.ProblemsJson), type.ModelPlaceholder,
            fields.OrderBy(f => f.Sort).Select(f => new IntakeFieldDto(f.Key, f.Label, f.Kind, f.Format,
                Strings(f.OptionsJson), f.Placeholder, f.Help, f.Required)).ToArray());

    public async Task<Result<IntakeCatalog>> Catalog(CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        var company = await db.Companies.AsNoTracking().SingleAsync(c => c.Id == companyId, ct);
        var types = await Types(companyId).AsNoTracking().OrderBy(t => t.Sort).ThenBy(t => t.Name).ToListAsync(ct);
        var ids = types.Select(t => t.Id).ToArray();
        var fields = (await db.EquipmentFields.AsNoTracking().Where(f => ids.Contains(f.EquipmentTypeId)).ToListAsync(ct))
            .ToLookup(f => f.EquipmentTypeId);
        var techs = await db.Memberships.Where(m => m.Status == MembershipStatus.Active && TechnicianRoles.Contains(m.Role))
            .Select(m => m.UserId).ToListAsync(ct);
        var names = await people.GetAsync(techs, ct);
        var prefs = company.ReadTechnicalPreferences();
        var orderedTypes = prefs.WorkshopFocus switch
        {
            "Mobile" => types.OrderByDescending(t => t.Code == "celular"),
            "Computing" => types.OrderByDescending(t => t.Code is "laptop" or "escritorio"),
            _ => types.AsEnumerable(),
        };
        return new IntakeCatalog(orderedTypes.Select(t => TypeRow(t, fields[t.Id])).ToArray(),
            prefs.DefaultDeliveryDays, Today(company).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            names.Values.OrderBy(n => n.FullName).Select(n => new PersonRef(n.Id, n.FullName)).ToArray(),
            prefs.EffectivePaymentMethods().ToArray(), prefs.Workshop?.MinimumDeposit ?? 0, prefs.EffectiveReceiptFormat());
    }

    public async Task<Result<IntakeTypeDto>> AddType(IntakeCatalogUpdate input, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } company) return Guard.NoCompany;
        var fields = input.Campos ?? [];
        if (input.Codigo is not { Length: >= 2 and <= 40 } || !input.Codigo.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_') ||
            input.Nombre?.Trim().Length is not (>= 1 and <= 60) || input.Icono?.Length is not (>= 1 and <= 40) ||
            input.PlaceholderModelo?.Length > 100 || fields.Length > 24 ||
            !ValidOptions(input.MarcasSugeridas) || !ValidOptions(input.Accesorios) || !ValidOptions(input.Danos) || !ValidOptions(input.ProblemasFrecuentes) ||
            fields.Any(f => f.Clave?.Length is not (>= 1 and <= 48) || f.Etiqueta?.Trim().Length is not (>= 1 and <= 120) ||
                f.Placeholder?.Length > 120 || f.Ayuda?.Length > 240 || !Enum.IsDefined(f.Tipo) ||
                f.Formato is { } format && !Enum.IsDefined(format) || !ValidOptions(f.Opciones) ||
                f.Tipo == IntakeFieldKind.Seleccion && f.Opciones is not { Length: > 0 }) ||
            fields.Select(f => f.Clave).Distinct(StringComparer.Ordinal).Count() != fields.Length)
            return Error.Validation("intake.type", "Revisa los campos, el código y las opciones del tipo de equipo.");
        if (await db.EquipmentTypes.AnyAsync(t => t.Code == input.Codigo && (t.CompanyId == null || t.CompanyId == company), ct))
            return Error.Conflict("intake.type_duplicate", "Ese código de equipo ya existe.");
        var type = EquipmentType.Create(Guid.CreateVersion7(), company, input.Codigo, input.Nombre.Trim(), input.Icono,
            input.Orden, input.MarcasSugeridas ?? [], input.Accesorios ?? [], input.Danos ?? [], input.ProblemasFrecuentes ?? [], input.PlaceholderModelo);
        var definitions = fields.Select((f, index) => EquipmentField.Create(Guid.CreateVersion7(), type.Id, f.Clave,
            f.Etiqueta, f.Tipo, index + 1, f.Opciones, f.Formato, f.Ayuda, f.Placeholder, f.Obligatorio)).ToArray();
        db.EquipmentTypes.Add(type);
        db.EquipmentFields.AddRange(definitions);
        await db.SaveChangesAsync(ct);
        return TypeRow(type, definitions);
    }

    private static bool ValidOptions(string[]? options) => options is null ||
        options.Length <= 50 && options.All(value => value?.Trim().Length is >= 1 and <= 100);

    public async Task<Result<Done>> UpdateSettings(IntakeCompanySettings settings, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } company) return Guard.NoCompany;
        if (settings.DiasEntregaPorDefecto is < 0 or > 365 || settings.CondicionesServicio?.Length > 4000)
            return Error.Validation("intake.settings", "Revisa el plazo de entrega y el texto del comprobante.");
        var record = await db.Companies.SingleAsync(c => c.Id == company, ct);
        record.SetTechnicalPreferences(record.ReadTechnicalPreferences() with
        {
            DefaultDeliveryDays = settings.DiasEntregaPorDefecto,
            ServiceTerms = settings.CondicionesServicio?.Trim() ?? "",
        });
        await db.SaveChangesAsync(ct);
        return new Done();
    }

    public async Task<Result<IReadOnlyList<IntakeCustomer>>> Customers(string? search, Guid? id, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var candidates = db.Customers.AsNoTracking().Where(c => c.Segment != CustomerSegment.Inactive);
        if (id is { } customer) candidates = candidates.Where(c => c.Id == customer);
        else if (search?.Trim() is { Length: > 0 } q)
        {
            var term = CustomerDirectory.Normalize(q[..Math.Min(160, q.Length)]);
            var digits = new string(term.Where(char.IsAsciiDigit).ToArray());
            var phone = digits.Length > 0 && term.All(c => char.IsAsciiDigit(c) || char.IsWhiteSpace(c) || "+()-.".Contains(c));
            candidates = candidates.Where(c => EF.Property<string>(c, "DirectoryName").Contains(term) ||
                c.IdNumber.Contains(term) || phone && EF.Property<string>(c, "DirectoryPhone").Contains(digits));
        }
        var rows = await candidates.OrderBy(c => c.Name).ThenBy(c => c.Id).Take(12)
            .Select(c => new IntakeCustomer(c.Id, c.Name, c.IdNumber, c.Phone,
                db.ServiceOrders.Count(o => o.CustomerId == c.Id && o.Status != ServiceOrderStatus.Delivered))).ToListAsync(ct);
        return Result.Success<IReadOnlyList<IntakeCustomer>>(rows);
    }

    public async Task<Result<IntakeCustomer>> AddCustomer(IntakeQuickCustomer input, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var id = input.Identificacion?.Trim() ?? "";
        if (!DirectoryImport.ValidDocument(id) || input.Nombre?.Trim().Length is not (>= 1 and <= 160) || input.Telefono?.Length > 40)
            return Error.Validation("intake.customer", "Escribe el nombre y una cédula o RUC ecuatoriano válido.");
        if (id != CustomerIdentification.FinalNumber && await db.Customers.AnyAsync(c => c.IdNumber == id, ct))
            return Error.Conflict("customer.id_taken", "Ya existe un cliente con esa identificación.");
        var type = CustomerIdentification.Infer(id) == IdentificationType.Ruc ? PersonType.Legal : PersonType.Natural;
        var customer = Customer.Create(input.Nombre, id, type, null, null, input.Telefono, null, null);
        db.Customers.Add(customer);
        await db.SaveChangesAsync(ct);
        return new IntakeCustomer(customer.Id, customer.Name, customer.IdNumber, customer.Phone, 0);
    }

    public async Task<Result<QuickHistory>> History(string? serial, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        if (serial?.Trim() is not { Length: > 0 and <= 60 } value)
            return new QuickHistory(0, null, null);
        var normalized = value.ToUpperInvariant();
        var query = db.ServiceOrders.AsNoTracking().Where(o => o.SerialNumber.ToUpper() == normalized);
        var count = await query.CountAsync(ct);
        if (count == 0) return new QuickHistory(0, null, null);
        var last = await query.OrderByDescending(o => o.ReceivedAt).ThenByDescending(o => o.Number)
            .Select(o => new { o.Number, o.Prefix, o.WorkPerformed, o.ReceivedAt }).FirstAsync(ct);
        var company = await db.Companies.AsNoTracking().SingleAsync(c => c.Id == companyId, ct);
        var today = Today(company);
        var warranty = await query.Where(o => o.WarrantyUntil >= today).Select(o => o.WarrantyUntil).MaxAsync(ct);
        return new QuickHistory(count, new QuickOrder(ServiceOrder.FormatCode(last.Number, last.Prefix), last.WorkPerformed, last.ReceivedAt), warranty);
    }

    public static async Task<int> NextNumber(IAppDbContext db, Guid company, CancellationToken ct)
    {
        var prefs = (await db.Companies.AsNoTracking().SingleAsync(x => x.Id == company, ct)).ReadTechnicalPreferences();
        return Math.Max(prefs.Workshop?.Next ?? 1001, await Nexo.Application.Settings.WorkshopConfiguration.LastUsed(db, company, ct) + 1);
    }

    public async Task<Result<string>> Next(CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var company = await db.Companies.AsNoTracking().SingleAsync(c => c.Id == tenant.CompanyId, ct);
        return ServiceOrder.FormatCode(await NextNumber(db, company.Id, ct), company.ReadTechnicalPreferences().Workshop?.Prefix);
    }

    public Task<Result<IntakeCreated>> Receive(IntakeUpload input, IReadOnlyList<IntakeImagePayload> photos,
        IntakeImagePayload? signature, CancellationToken ct) =>
        tenant.CompanyId is { } company && user.UserId is { } actor
            ? transactions.RunAsync(company, token => Receive(company, actor, input, photos, signature, token), ct)
            : Task.FromResult<Result<IntakeCreated>>(Guard.NoCompany);

    private async Task<Result<IntakeCreated>> Receive(Guid companyId, Guid actor, IntakeUpload input,
        IReadOnlyList<IntakeImagePayload> photos, IntakeImagePayload? signature, CancellationToken ct)
    {
        if (input.SolicitudId == Guid.Empty) return Error.Validation("intake.submission", "Vuelve a abrir la recepción.");
        var existing = await db.ServiceIntakes.AsNoTracking().SingleOrDefaultAsync(x => x.SubmissionId == input.SolicitudId, ct);
        if (existing is not null)
        {
            var saved = await db.ServiceOrders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == existing.OrderId, ct);
            if (saved is null || saved.ReceivedByUserId != actor) return Missing;
            return Created(saved, existing);
        }
        var company = await db.Companies.AsNoTracking().SingleAsync(c => c.Id == companyId, ct);
        var prefs = company.ReadTechnicalPreferences();
        var type = await Types(companyId).AsNoTracking().SingleOrDefaultAsync(t => t.Id == input.TipoEquipoId, ct);
        var errors = new Dictionary<string, string[]>();
        void ErrorFor(string field, string message) => errors[field] = [message];
        if (type is null) ErrorFor("tipoEquipoId", "Selecciona un tipo de equipo activo.");
        if (!await db.Customers.AnyAsync(c => c.Id == input.ClienteId && c.Segment != CustomerSegment.Inactive, ct))
            ErrorFor("clienteId", "Selecciona un cliente activo de la empresa.");
        if (!await db.Memberships.AnyAsync(m => m.UserId == input.TecnicoId && m.Status == MembershipStatus.Active && TechnicianRoles.Contains(m.Role), ct))
            ErrorFor("tecnicoId", "Selecciona un técnico activo de la empresa.");
        if (input.FallaReportada?.Trim().Length is not (>= 10 and <= 1000))
            ErrorFor("fallaReportada", "Describe la falla con entre 10 y 1.000 caracteres.");
        if (DateRules.Check(DateField.Promise, input.FechaEntregaEstimada, Today(company)) is { } dateError) ErrorFor("fechaEntregaEstimada", dateError.Message);
        if (input.Marca?.Length > 60) ErrorFor("marca", "La marca admite hasta 60 caracteres.");
        if (input.Modelo?.Length > 80) ErrorFor("modelo", "El modelo admite hasta 80 caracteres.");
        if (input.Serie?.Length > 60) ErrorFor("serie", "La serie admite hasta 60 caracteres.");
        if (input.EstadoFisico?.Length > 500) ErrorFor("estadoFisico", "El estado físico admite hasta 500 caracteres.");
        if (input.Observaciones?.Length > 1000) ErrorFor("observaciones", "Las observaciones admiten hasta 1.000 caracteres.");
        if (!Enum.IsDefined(input.EnciendeAlRecibir) || !Enum.IsDefined(input.Prioridad)) ErrorFor("prioridad", "Revisa el encendido y la prioridad.");
        if (!ValidMoney(input.ValorEstimado ?? 0)) ErrorFor("valorEstimado", "Ingresa un importe no negativo con hasta dos decimales.");
        if (!ValidMoney(input.Abono) || input.Abono > (input.ValorEstimado ?? 0) ||
            input.Cancelado && (input.ValorEstimado is null || input.Abono != input.ValorEstimado))
            ErrorFor("abono", "El abono no puede superar el estimado y debe igualarlo cuando se cancela.");
        if (input.Abono > 0 && (!prefs.EffectivePaymentMethods().Contains(input.FormaPago)))
            ErrorFor("formaPago", "Selecciona una forma de pago habilitada.");
        if (!ValidOptions(input.Accesorios) || input.Accesorios?.Sum(a => a.Length + 2) > 950) ErrorFor("accesorios", "Revisa la lista de accesorios.");
        if (!ValidOptions(input.DanosVisibles)) ErrorFor("danosVisibles", "Revisa la lista de daños.");
        var labels = input.EtiquetasFotos ?? [];
        if (labels.Length != photos.Count || labels.Any(label => !PhotoLabels.Contains(label))) ErrorFor("fotos", "Revisa las etiquetas de las fotos.");
        var definitions = type is null ? [] : await db.EquipmentFields.AsNoTracking().Where(f => f.EquipmentTypeId == type.Id).ToListAsync(ct);
        var values = input.Campos ?? [];
        if (values.Keys.Any(key => definitions.All(field => field.Key != key))) ErrorFor("campos", "El tipo de equipo cambió. Vuelve a elegirlo.");
        foreach (var field in definitions)
        {
            var value = values.GetValueOrDefault(field.Key)?.Trim();
            if (string.IsNullOrEmpty(value))
            {
                if (field.Required) ErrorFor("campos." + field.Key, "Completa este campo.");
            }
            else if (!IntakeRules.ValidValue(field, value)) ErrorFor("campos." + field.Key, "Revisa el formato de este campo.");
            else if (IntakeRules.CheckDate(field, value, Today(company)) is { } fieldDate) ErrorFor("campos." + field.Key, fieldDate.Message);
        }
        if (errors.Count > 0) return Error.Validation("intake.invalid", "Revisa los datos de la recepción.") with { Details = errors };

        var now = clock.GetUtcNow();
        if (await PlanLimits.CheckOrdersAsync(db, companyId, now, ct) is { } full) return full;
        if (await PlanLimits.CheckStorageAsync(db, companyId, photos.Sum(p => (long)p.Bytes.Length), ct) is { } noSpace) return noSpace;
        var accessories = Clean(input.Accesorios);
        var order = ServiceOrder.Receive(companyId, await NextNumber(db, companyId, ct), input.ClienteId, null, type!.Name,
            input.Marca ?? "", input.Modelo ?? "", input.Serie ?? "", string.Join(", ", accessories), input.EstadoFisico ?? "",
            input.FallaReportada!, actor, input.TecnicoId, now);
        var pricing = order.SetReceptionTerms(input.ValorEstimado, input.Abono, input.FormaPago, input.Observaciones);
        if (pricing.IsFailure) return pricing.Error!;
        order.SetPrefix(prefs.Workshop?.Prefix ?? "ST-");
        order.SetReviewFee(prefs.FeeFor(type.Name));
        db.ServiceOrders.Add(order);
        var receipt = ServiceIntake.Create(order, type.Id, input.SolicitudId, input.EnciendeAlRecibir, input.Prioridad,
            input.FechaEntregaEstimada, input.Cancelado, accessories, Clean(input.DanosVisibles),
            Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)), prefs.ServiceTerms ?? "");
        db.ServiceIntakes.Add(receipt);
        foreach (var field in definitions)
        {
            var value = values.GetValueOrDefault(field.Key)?.Trim();
            if (string.IsNullOrEmpty(value)) continue;
            if (field.Kind == IntakeFieldKind.Secreto) db.ServiceEquipmentSecrets.Add(ServiceEquipmentSecret.Create(order,
                field.Key, crypto.Encrypt(companyId, order.Id, field.Key, value), now));
            else db.ServiceEquipmentValues.Add(ServiceEquipmentValue.Create(order, field.Key, value));
        }
        for (var index = 0; index < photos.Count; index++)
            db.ServiceIntakeImages.Add(ServiceIntakeImage.Create(order, labels[index], index, false, photos[index].Bytes, photos[index].Mime, now));
        if (await receiverSignature.GetForCurrentUser(ct) is { } receiver)
            db.ServiceIntakeImages.Add(ServiceIntakeImage.Create(order, IntakeReceipts.ReceiverSignatureLabel,
                photos.Count + 1, true, receiver, "image/png", now));
        if (signature is not null)
            db.ServiceIntakeImages.Add(ServiceIntakeImage.Create(order, "Firma del cliente", photos.Count, true, signature.Bytes, signature.Mime, now));
        await db.SaveChangesAsync(ct);
        return Created(order, receipt);
    }

    private static bool ValidMoney(decimal value) => value is >= 0 and <= 9999999999.99m && decimal.Round(value, 2) == value;
    private static string[] Clean(IEnumerable<string>? values) => values?.Select(s => s.Trim()).Distinct().ToArray() ?? [];
    private static IntakeCreated Created(ServiceOrder order, ServiceIntake receipt) => new(order.Id, order.Code,
        $"/api/servicio/ordenes/{order.Id}/comprobante", $"/api/servicio/seguimiento/{receipt.TrackingToken}");

    public async Task<Result<IntakeDetail>> Detail(Guid id, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var receipt = await db.ServiceIntakes.AsNoTracking().SingleOrDefaultAsync(x => x.OrderId == id, ct);
        if (receipt is null) return Missing;
        var fields = await db.ServiceEquipmentValues.AsNoTracking().Where(x => x.OrderId == id).ToDictionaryAsync(x => x.FieldKey, x => x.Value, ct);
        var files = await db.ServiceIntakeImages.AsNoTracking().Where(x => x.OrderId == id && (!x.IsSignature || x.Label != IntakeReceipts.ReceiverSignatureLabel)).OrderBy(x => x.Sort)
            .Select(x => new IntakeFileInfo(x.Id, x.Label, x.Sort, x.IsSignature, x.Bytes,
                "/api/servicio/ordenes/" + id + "/archivos/" + x.Id)).ToListAsync(ct);
        return new IntakeDetail(receipt.Power, receipt.Priority, Strings(receipt.AccessoriesJson), Strings(receipt.DamageJson),
            receipt.EstimatedDelivery, receipt.PaidInFull, fields, files);
    }

    public async Task<Result<Dictionary<string, string>>> ReadSecrets(Guid orderId, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } company || user.UserId is not { } actor || user.IsSupportSession) return Guard.NoCompany;
        var order = await db.ServiceOrders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == orderId, ct);
        if (order is null || user.Role == CompanyRole.Technician && order.TechnicianUserId != actor) return Missing;
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (order.IsClosed) return values;
        var rows = await db.ServiceEquipmentSecrets.AsNoTracking()
            .Where(s => s.OrderId == orderId && s.ErasedAt == null && s.Ciphertext != null).ToListAsync(ct);
        foreach (var row in rows) values[row.FieldKey] = crypto.Decrypt(company, orderId, row.FieldKey, row.Ciphertext!);
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Company, AuditCategory.Security, company, clock.GetUtcNow(), actor,
            user.Name, "service.secrets_viewed", "Consultó los secretos de una orden de servicio.", "ServiceOrder", orderId.ToString()));
        await db.SaveChangesAsync(ct);
        return values;
    }

    public async Task<Result<IntakeFile>> File(Guid orderId, Guid id, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var document = await db.ServiceIntakeImages.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.OrderId == orderId, ct);
        if (document is null || await store.LoadAsync(document.Content, document.StorageKey, ct) is not { } content) return Missing;
        return new IntakeFile(content, document.Mime);
    }

    public async Task<Result<PublicIntakeStatus>> Track(string token, CancellationToken ct)
    {
        if (token.Length != 64 || !token.All(char.IsAsciiHexDigitLower)) return Missing;
        var status = await (from r in system.ServiceIntakes.AsNoTracking()
            join o in system.ServiceOrders.AsNoTracking() on r.OrderId equals o.Id
            join c in system.Companies.AsNoTracking() on r.CompanyId equals c.Id
            where r.TrackingToken == token && c.Status == CompanyStatus.Active
            select new PublicIntakeStatus(o.Number, o.Status, o.StateSince, r.EstimatedDelivery,
                o.Notes.Where(n => n.VisibleToCustomer).OrderBy(n => n.At).Select(n => n.Text).ToArray())).SingleOrDefaultAsync(ct);
        if (status is null) return Missing;
        return status;
    }
}
public sealed record PublicIntakeStatus(int Number, ServiceOrderStatus Status, DateTimeOffset Updated, DateOnly Delivery, string[] Notes);

