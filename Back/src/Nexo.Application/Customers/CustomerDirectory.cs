using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Customers;
using Nexo.Domain.Service;

namespace Nexo.Application.Customers;

public sealed record DirectoryFilters(string? Q = null, string? Tipo = null, string? Filtro = null,
    string? Orden = null, int Pagina = 1, int Tamano = 10);
public sealed record DirectoryServiceStamp(ServiceOrderStatus Estado, DateTimeOffset Fecha);
public sealed record DirectoryItem(Guid Id, string Nombre, PersonType Tipo, string Identificacion,
    string TipoIdentificacion, string? Telefono, string? Correo, int EquiposEnTaller,
    DirectoryServiceStamp? UltimoServicio, DateTimeOffset CreadoEn, bool Incomplete);
public sealed record DirectoryPage(IReadOnlyList<DirectoryItem> Items, int Total, int Pagina, int Tamano);
public sealed record DirectorySummary(int Total, int ConEquiposEnTaller, int NuevosMes, int SinContacto);
public sealed record DirectoryEquipment(Guid Id, string Codigo, string Equipo, ServiceOrderStatus Estado, DateTimeOffset IngresadoEn);
public sealed record DirectoryDetail(Guid Id, string Nombre, PersonType Tipo, string Identificacion, string TipoIdentificacion,
    string? Telefono, string? Correo, string? Direccion, DateTimeOffset CreadoEn, string Notas,
    int Ordenes, decimal Facturado, IReadOnlyList<DirectoryEquipment> Equipos);
public sealed record DirectoryEvent(Guid Id, Guid? OrdenId, string Tipo, ServiceOrderStatus? Estado, string? Equipo, DateTimeOffset Fecha);
public sealed record DirectoryCreate(string Nombre, string Identificacion, PersonType Tipo, string? Telefono, string? Correo, string? Direccion);
public sealed record DirectoryNotes(string? Notas, string? Anteriores);
public sealed record DirectoryContact(string? Nombre, string? Telefono, string? Correo, string? Direccion,
    bool CambiarTelefono, bool CambiarCorreo, bool CambiarDireccion);

public sealed record DuplicateCustomer(Guid Id, string Nombre, int Ordenes, bool Identificacion, bool Celular);
public sealed record CustomerVerification(bool Valida, bool Advertencia, string? Mensaje, IReadOnlyList<DuplicateCustomer> Duplicados);

public sealed class CustomerDirectory(IAppDbContext db, ITenantContext tenant, TimeProvider clock)
{
    internal const string Accents = "áàâäãåéèêëíìîïóòôöõúùûüñç";
    internal const string Ascii = "aaaaaaeeeeiiiiooooouuuunc";
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Guayaquil");

    public static string Normalize(string text) => new(text.Trim().Normalize(NormalizationForm.FormC).ToLowerInvariant().Select(c =>
    {
        var index = Accents.IndexOf(c);
        return index < 0 ? c : Ascii[index];
    }).ToArray());

    private DateTimeOffset MonthStart()
    {
        var current = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Zone);
        return new DateTimeOffset(current.Year, current.Month, 1, 0, 0, 0, current.Offset).ToUniversalTime();
    }

    private IQueryable<Customer> Customers() => db.Customers.AsNoTracking().Where(c => c.Segment != CustomerSegment.Inactive);
    private IQueryable<ServiceOrder> Orders(Guid id) => db.ServiceOrders.AsNoTracking().Where(o => o.CustomerId == id);
    private static string IdType(string value) => value.Length == 13 ? "RUC" : "Cédula";

    private IQueryable<Customer> Filter(DirectoryFilters filter)
    {
        var query = Customers();
        if (filter.Filtro == "sinwhatsapp") query = query.Where(c => !c.AcceptsWhatsApp);
        if (filter.Tipo is "personas") query = query.Where(c => c.PersonType == PersonType.Natural);
        if (filter.Tipo is "empresas") query = query.Where(c => c.PersonType == PersonType.Legal);
        if (filter.Filtro is "taller")
            query = query.Where(c => db.ServiceOrders.Any(o => o.CustomerId == c.Id && o.Status != ServiceOrderStatus.Delivered));
        if (filter.Filtro is "nuevos")
        {
            var start = MonthStart();
            query = query.Where(c => c.CreatedAt >= start);
        }
        if (filter.Filtro is "sincontacto") query = query.Where(c => c.Phone == null && c.Email == null);
        if (!string.IsNullOrWhiteSpace(filter.Q))
        {
            var term = Normalize(filter.Q[..Math.Min(160, filter.Q.Length)]);
            var digits = new string(term.Where(char.IsAsciiDigit).ToArray());
            var phoneTerm = digits.Length > 0 && term.All(c => char.IsAsciiDigit(c) || char.IsWhiteSpace(c) || "+()-.".Contains(c));
            query = query.Where(c => EF.Property<string>(c, "DirectoryName").Contains(term) || c.IdNumber.Contains(term) ||
                phoneTerm && EF.Property<string>(c, "DirectoryPhone").Contains(digits));
        }
        return query;
    }

    private IQueryable<DirectoryItem> Project(IQueryable<Customer> query, string? order)
    {
        var ordered = order switch
        {
            "za" => query.OrderByDescending(c => EF.Property<string>(c, "DirectoryName")).ThenBy(c => c.Id),
            "recientes" => query.OrderByDescending(c => c.CreatedAt).ThenBy(c => c.Id),
            "servicio" => query.OrderByDescending(c => db.ServiceOrders
                .Where(o => o.CustomerId == c.Id).Select(o => (DateTimeOffset?)(o.DeliveredAt ??
                    o.StatusChanges.Select(change => (DateTimeOffset?)change.At).Max() ?? o.ReceivedAt)).Max() ?? DateTimeOffset.UnixEpoch)
                .ThenBy(c => EF.Property<string>(c, "DirectoryName")).ThenBy(c => c.Id),
            _ => query.OrderBy(c => EF.Property<string>(c, "DirectoryName")).ThenBy(c => c.Id),
        };
        return ordered.Select(c => new DirectoryItem(c.Id, c.Name, c.PersonType, c.IdNumber,
            c.IdNumber.Length == 13 ? "RUC" : "Cédula", c.Phone, c.Email,
            db.ServiceOrders.Count(o => o.CustomerId == c.Id && o.Status != ServiceOrderStatus.Delivered),
            db.ServiceOrders.Where(o => o.CustomerId == c.Id)
                .Select(o => new { o.Status, o.Number, Date = o.DeliveredAt ??
                    o.StatusChanges.Select(change => (DateTimeOffset?)change.At).Max() ?? o.ReceivedAt })
                .OrderByDescending(o => o.Date).ThenByDescending(o => o.Number)
                .Select(o => new DirectoryServiceStamp(o.Status, o.Date)).FirstOrDefault(),
            c.CreatedAt, c.Incomplete));
    }

    public async Task<Result<DirectoryPage>> List(DirectoryFilters filters, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var query = Filter(filters);
        if (filters.Filtro == "incompletos")
        {
            // El dígito verificador se calcula en el dominio antes de paginar.
            var candidates = await query.Where(c => !string.IsNullOrWhiteSpace(c.Mobile) &&
                !string.IsNullOrWhiteSpace(c.Email) && !string.IsNullOrWhiteSpace(c.Address) &&
                !string.IsNullOrWhiteSpace(c.PersonType == PersonType.Legal ? c.LegalName : c.FirstNames))
                .Select(c => new { c.Id, c.IdentificationType, c.IdNumber }).ToListAsync(ct);
            var complete = candidates.Where(c => CustomerIdentification.Check(c.IdentificationType, c.IdNumber).Valid)
                .Select(c => c.Id).ToArray();
            query = query.Where(c => !complete.Contains(c.Id));
        }
        var total = await query.CountAsync(ct);
        var size = filters.Tamano is 10 or 25 or 50 ? filters.Tamano : 10;
        var page = Math.Clamp(filters.Pagina, 1, Math.Max(1, (total - 1) / size + 1));
        var entries = await Project(query, filters.Orden).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new DirectoryPage(entries, total, page, size);
    }

    public async Task<Result<DirectorySummary>> Summary(CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var start = MonthStart();
        var summary = await Customers().GroupBy(_ => 1).Select(g => new DirectorySummary(g.Count(),
            g.Count(c => db.ServiceOrders.Any(o => o.CustomerId == c.Id && o.Status != ServiceOrderStatus.Delivered)),
            g.Count(c => c.CreatedAt >= start), g.Count(c => c.Phone == null && c.Email == null))).SingleOrDefaultAsync(ct);
        return summary ?? new DirectorySummary(0, 0, 0, 0);
    }

    public async Task<Result<DirectoryDetail>> Detail(Guid id, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var customer = await Customers().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (customer is null) return CustomerShared.NotFound;
        var orders = Orders(id);
        var total = await orders.CountAsync(ct);
        var open = await orders.Where(o => o.Status != ServiceOrderStatus.Delivered)
            .OrderByDescending(o => o.ReceivedAt).ThenByDescending(o => o.Number)
            .Select(o => new { o.Id, o.Number, o.Prefix, o.DeviceType, o.Brand, o.Model, o.Status, o.ReceivedAt }).ToListAsync(ct);
        var billed = await db.Sales.Where(s => s.CustomerId == id).SelectMany(s => s.Lines)
            .SumAsync(line => Math.Round(line.Quantity * line.UnitPrice, 2), ct);
        return new DirectoryDetail(customer.Id, customer.Name, customer.PersonType, customer.IdNumber, IdType(customer.IdNumber),
            customer.Phone, customer.Email, customer.Address, customer.CreatedAt, customer.DirectoryNotes, total, billed,
            open.Select(o => new DirectoryEquipment(o.Id, ServiceOrder.FormatCode(o.Number, o.Prefix),
                $"{o.DeviceType} {o.Brand} {o.Model}".Trim(), o.Status, o.ReceivedAt)).ToArray());
    }

    public async Task<Result<DirectoryEvent[]>> History(Guid id, int? max, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var customer = await Customers().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (customer is null) return CustomerShared.NotFound;
        var limit = max == 0 ? int.MaxValue : Math.Clamp(max ?? 5, 1, 500);
        var orders = Orders(id);
        var received = await orders.OrderByDescending(o => o.ReceivedAt).ThenByDescending(o => o.Id)
            .Take(limit).Select(o => new DirectoryEvent(o.Id, o.Id, "orden", o.Status,
                o.DeviceType + " " + o.Brand + " " + o.Model, o.ReceivedAt)).ToListAsync(ct);
        var changes = await orders.SelectMany(o => o.StatusChanges.Where(change => change.Status != ServiceOrderStatus.Received),
                (o, c) => new { Order = o.Id, c.Id, c.Status, c.At, o.DeviceType, o.Brand, o.Model })
            .OrderByDescending(c => c.At).ThenByDescending(c => c.Id).Take(limit)
            .Select(c => new DirectoryEvent(c.Id, c.Order, c.Status == ServiceOrderStatus.Delivered ? "entrega" : "estado",
                c.Status, c.DeviceType + " " + c.Brand + " " + c.Model, c.At)).ToListAsync(ct);
        return received.Concat(changes).Append(new DirectoryEvent(customer.Id, null, "cliente", null, null, customer.CreatedAt))
            .OrderByDescending(e => e.Fecha).ThenByDescending(e => e.Id).Take(limit).ToArray();
    }

    public async Task<Result<CustomerVerification>> Verify(IdentificationType type, string? number, string? phone, Guid? exclude, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } company) return Guard.NoCompany;
        if (!Enum.IsDefined(type)) return Error.Validation("customer.type", "Tipo de identificación no válido.");
        var doc = number?.Trim() ?? "";
        var check = CustomerIdentification.Check(type, doc);
        var lookup = doc.Length is > 0 and <= 40 && doc != CustomerIdentification.FinalNumber;
        var mobile = Customer.NormalizeMobile(phone);
        var matches = await db.Customers.AsNoTracking()
            .Where(c => c.CompanyId == company && c.Id != exclude &&
                (lookup && c.IdNumber == doc || mobile != null && c.Mobile == mobile))
            .OrderByDescending(c => c.IdNumber == doc).ThenBy(c => c.Name).Take(10)
            .Select(c => new DuplicateCustomer(c.Id, c.Name, db.ServiceOrders.Count(o => o.CompanyId == company && o.CustomerId == c.Id),
                lookup && c.IdNumber == doc, mobile != null && c.Mobile == mobile))
            .ToListAsync(ct);
        return new CustomerVerification(check.Valid, check.Warning, check.Message, matches);
    }

    public async Task<Result<Guid>> Create(DirectoryCreate input, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var name = input.Nombre?.Trim() ?? "";
        var doc = input.Identificacion?.Trim() ?? "";
        if (!Enum.IsDefined(input.Tipo) || name.Length is < 1 or > 160 || doc.Length is not (10 or 13) ||
            !CustomerIdentification.ValidLocal(doc) || (input.Tipo == PersonType.Legal) != (CustomerIdentification.Infer(doc) == IdentificationType.Ruc))
            return Error.Validation("customer.invalid", "Escribe un nombre y una identificación válidos para el tipo de cliente.");
        if (!ValidContact(input.Telefono, input.Correo, input.Direccion))
            return Error.Validation("customer.contact", "Revisa el teléfono, el correo y la dirección.");
        if (doc != CustomerIdentification.FinalNumber && await db.Customers.AnyAsync(c => c.IdNumber == doc, ct))
            return Error.Conflict("customer.id_taken", "Ya existe un cliente con esa identificación.");
        var customer = Customer.Create(name, doc, input.Tipo, null, input.Direccion, input.Telefono, input.Correo, null);
        db.Customers.Add(customer);
        await db.SaveChangesAsync(ct);
        return customer.Id;
    }

    public async Task<Result<Done>> Edit(Guid id, DirectoryContact input, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var customer = await db.Customers.SingleOrDefaultAsync(c => c.Id == id && c.Segment != CustomerSegment.Inactive, ct);
        if (customer is null) return CustomerShared.NotFound;
        var name = input.Nombre?.Trim() ?? customer.Name;
        if (name.Length is < 1 or > 160 || !ValidContact(input.Telefono, input.Correo, input.Direccion))
            return Error.Validation("customer.contact", "Revisa el nombre y los datos de contacto.");
        customer.UpdateContact(name, customer.IdNumber, customer.City, input.CambiarDireccion ? input.Direccion : customer.Address,
            input.CambiarTelefono ? input.Telefono : customer.Phone, input.CambiarCorreo ? input.Correo : customer.Email, customer.ContactName);
        await db.SaveChangesAsync(ct);
        return new Done();
    }

    public async Task<Result<Done>> Notes(Guid id, DirectoryNotes input, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        if (input.Notas?.Length > 4000) return Error.Validation("customer.notes", "La nota admite hasta 4.000 caracteres.");
        var customer = await db.Customers.SingleOrDefaultAsync(c => c.Id == id && c.Segment != CustomerSegment.Inactive, ct);
        if (customer is null) return CustomerShared.NotFound;
        if (input.Anteriores is not null && customer.DirectoryNotes != input.Anteriores && customer.DirectoryNotes != input.Notas)
            return Error.Conflict("customer.notes_changed", "Otra persona cambió las notas. Vuelve a abrir la ficha antes de editarlas.");
        customer.SetDirectoryNotes(input.Notas ?? "");
        await db.SaveChangesAsync(ct);
        return new Done();
    }

    public async Task<Result<Done>> Deactivate(Guid id, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var customer = await db.Customers.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (customer is null) return CustomerShared.NotFound;
        customer.Classify(customer.PersonType, customer.Size, customer.Relationship, CustomerSegment.Inactive);
        await db.SaveChangesAsync(ct);
        return new Done();
    }

    public async IAsyncEnumerable<DirectoryItem> Export(DirectoryFilters filters,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var row in Project(Filter(filters), filters.Orden).AsAsyncEnumerable().WithCancellation(ct))
            if (filters.Filtro != "incompletos" || row.Incomplete) yield return row;
    }

    internal static bool ValidContact(string? phone, string? email, string? address) =>
        phone?.Length is not > 40 && address?.Length is not > 250 && email?.Length is not > 256 &&
        (string.IsNullOrWhiteSpace(email) || new EmailAddressAttribute().IsValid(email.Trim()));
}

