using Nexo.Domain.Common;

namespace Nexo.Domain.Customers;

public enum TaxpayerType { Sociedad, ContribuyenteEspecial, EntidadPublica, RimpeEmprendedor, RimpeNegocioPopular }
public enum CustomerContactRole { ApruebaPresupuestos, Pagos, RecibeEquipos, Sistemas }
public enum CustomerTerms { Contado, Credito }

public sealed partial class Customer
{
    private readonly List<CustomerContact> _contacts = [];
    public IReadOnlyList<CustomerContact> Contacts => _contacts;
    public IdentificationType IdentificationType { get; private set; }
    public string? OriginalName { get; private set; }
    public string? FirstNames { get; private set; }
    public string? LastNames { get; private set; }
    public DateOnly? BirthDate { get; private set; }
    public string? LegalName { get; private set; }
    public string? TradeName { get; private set; }
    public TaxpayerType? TaxpayerType { get; private set; }
    public string? Mobile { get; private set; }
    public string? Landline { get; private set; }
    public bool AcceptsWhatsApp { get; private set; }
    public DateTimeOffset? WhatsAppConsentAt { get; private set; }
    public Guid? WhatsAppConsentBy { get; private set; }
    public bool PrefersCall { get; private set; }
    public CustomerTerms Terms { get; private set; }
    public int? CreditDays { get; private set; }
    public string PriceList { get; private set; } = "General";
    public string? BillingEmail { get; private set; }
    public string[] Tags { get; private set; } = [];
    public string? Source { get; private set; }
    public Guid? SalespersonId { get; private set; }

    public bool Incomplete => !CustomerIdentification.Check(IdentificationType, IdNumber).Valid ||
        string.IsNullOrWhiteSpace(PersonType == PersonType.Legal ? LegalName : FirstNames) ||
        string.IsNullOrWhiteSpace(Mobile) || string.IsNullOrWhiteSpace(Email) || string.IsNullOrWhiteSpace(Address);

    public static string? NormalizeMobile(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length == 10 && digits.StartsWith("09", StringComparison.Ordinal)) digits = digits[1..];
        if (digits.Length == 9 && digits[0] == '9') digits = "593" + digits;
        if (digits.StartsWith("593", StringComparison.Ordinal)) return digits.Length == 12 && digits[3] == '9' ? "+" + digits : null;
        return phone.StartsWith('+') && digits.Length is >= 8 and <= 15 && digits[0] != '0' ? "+" + digits : null;
    }

    private void SplitName()
    {
        var parts = Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var boundary = parts.Length >= 4 ? parts.Length - 2 : 1;
        LegalName = PersonType == PersonType.Legal ? Name : null;
        FirstNames = LegalName == null ? Clean(string.Join(' ', parts.Take(boundary))) : null;
        LastNames = LegalName == null ? Clean(string.Join(' ', parts.Skip(boundary))) : null;
    }

    public void SetPerson(string firstNames, string? lastNames, DateOnly? birthDate, IdentificationType type, string number)
    {
        if (type is IdentificationType.Ruc or IdentificationType.Exterior || _contacts.Count > 0)
            throw new ArgumentException("Revisa el documento y los contactos de la persona.");
        PersonType = PersonType.Natural;
        IdentificationType = type;
        IdNumber = type == IdentificationType.ConsumidorFinal ? CustomerIdentification.FinalNumber : number.Trim();
        if (type == IdentificationType.ConsumidorFinal)
        {
            firstNames = "Consumidor final";
            lastNames = null;
            birthDate = null;
            City = Address = Phone = Mobile = Landline = Email = ContactName = null;
        }
        FirstNames = Clean(firstNames);
        LastNames = Clean(lastNames);
        BirthDate = birthDate;
        LegalName = TradeName = BillingEmail = null;
        TaxpayerType = null;
        Name = $"{FirstNames} {LastNames}".Trim();
    }

    public void SetCompany(string legalName, string? tradeName, TaxpayerType taxpayer, IdentificationType type, string number)
    {
        if (type is not (IdentificationType.Ruc or IdentificationType.Exterior)) throw new ArgumentException("Documento de empresa no válido.");
        PersonType = PersonType.Legal;
        IdentificationType = type;
        IdNumber = number.Trim();
        Name = legalName.Trim();
        LegalName = Name;
        TradeName = Clean(tradeName);
        TaxpayerType = taxpayer;
        FirstNames = LastNames = null;
        BirthDate = null;
    }

    public bool MissingInvoiceName => string.IsNullOrWhiteSpace(PersonType == PersonType.Legal ? LegalName : FirstNames);

    public void EnsureDisplayName()
    {
        if (!string.IsNullOrWhiteSpace(Name)) return;
        var label = $"Sin nombre · {(IdNumber.Length > 0 ? IdNumber : Mobile ?? Email)}";
        Name = label[..Math.Min(160, label.Length)];
    }

    public void CompleteInvoice(string name, string number, IdentificationType type, string mobile, string email, string address)
    {
        if (MissingInvoiceName) { Name = name; SplitName(); }
        IdNumber = number;
        IdentificationType = type;
        Email = email;
        SetPhones(mobile, Landline);
        Address = address;
        var primary = SiteAddresses.FirstOrDefault(a => a.Primary);
        if (primary == null) AddSiteAddress("Principal", address, null, null, null, null, null, true);
        else if (primary.Address != address)
            primary.Revise(null, address, City, primary.Reference, primary.Latitude, primary.Longitude, primary.ContactName, primary.ContactPhone);
    }

    public void SetPhones(string? mobile, string? landline)
    {
        Mobile = NormalizeMobile(mobile);
        Landline = Clean(landline);
        Phone = Mobile ?? Landline;
    }

    public bool AnswerWhatsApp(bool accepted, Guid actor, DateTimeOffset now)
    {
        if (WhatsAppConsentAt.HasValue || AcceptsWhatsApp) return false;
        AcceptsWhatsApp = accepted;
        WhatsAppConsentAt = now;
        WhatsAppConsentBy = actor;
        return true;
    }

    public void SetPreferences(bool acceptsWhatsApp, bool prefersCall, Guid actor, DateTimeOffset now)
    {
        if (AcceptsWhatsApp != acceptsWhatsApp)
        {
            AcceptsWhatsApp = acceptsWhatsApp;
            WhatsAppConsentAt = now;
            WhatsAppConsentBy = actor;
        }
        PrefersCall = prefersCall;
    }

    public void SetCommercialTerms(CustomerTerms terms, int? days, string priceList, string? billingEmail,
        IEnumerable<string> tags, string? source, Guid? salespersonId)
    {
        if (terms == CustomerTerms.Credito && days is not > 0) throw new ArgumentException("Indica los días de crédito.");
        Terms = terms;
        CreditDays = terms == CustomerTerms.Credito ? days : null;
        PriceList = Clean(priceList) ?? "General";
        BillingEmail = PersonType == PersonType.Legal ? Clean(billingEmail) : null;
        Tags = tags.Select(t => t.Trim()).Where(t => t.Length != 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        Source = Clean(source);
        SalespersonId = salespersonId;
    }

    public CustomerContact AddContact(string name, CustomerContactRole role, string? mobile, string? email)
    {
        if (PersonType != PersonType.Legal) throw new InvalidOperationException("Solo las empresas admiten contactos.");
        var contact = new CustomerContact(CompanyId, Id, name.Trim(), role, NormalizeMobile(mobile), Clean(email));
        _contacts.Add(contact);
        return contact;
    }
}

public sealed class CustomerContact : Entity, ITenantEntity
{
    private CustomerContact() { }
    public Guid CompanyId { get; private set; }
    public Guid CustomerId { get; private set; }
    public string Name { get; private set; } = "";
    public CustomerContactRole Role { get; private set; }
    public string? Mobile { get; private set; }
    public string? Email { get; private set; }

    internal CustomerContact(Guid company, Guid customer, string name, CustomerContactRole role, string? mobile, string? email)
    {
        CompanyId = company;
        CustomerId = customer;
        Name = name;
        Role = role;
        Mobile = mobile;
        Email = email;
    }
}
