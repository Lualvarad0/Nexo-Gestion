using Nexo.Domain.Common;

namespace Nexo.Domain.Customers;

public sealed partial class Customer
{
    private readonly List<CustomerAddress> _siteAddresses = [];
    public IReadOnlyList<CustomerAddress> SiteAddresses => _siteAddresses;

    public void ClearProfileContacts() => _contacts.Clear();
    public void KeepAddresses(HashSet<Guid> ids) => _siteAddresses.RemoveAll(a => !ids.Contains(a.Id));

    public CustomerAddress AddSiteAddress(string alias, string address, string? reference, double? latitude, double? longitude,
        string? contact, string? phone, bool primary, string? city = null)
    {
        var entry = CustomerAddress.Create(CompanyId, Id, alias, address, reference, latitude, longitude, contact, phone, primary, city ?? (primary ? City : null));
        _siteAddresses.Add(entry);
        return entry;
    }
}

public sealed class CustomerAddress : Entity, ITenantEntity
{
    private CustomerAddress() { }
    public Guid CompanyId { get; private set; }
    public Guid CustomerId { get; private set; }
    public string Alias { get; private set; } = "";
    public string Address { get; private set; } = "";
    public string? City { get; private set; }
    public string? Reference { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public string? ContactName { get; private set; }
    public string? ContactPhone { get; private set; }
    public void Revise(string? alias, string address, string? city, string? reference, double? latitude, double? longitude, string? contact, string? phone)
    {
        Alias = alias ?? Alias;
        Address = address;
        City = city;
        Reference = reference;
        Latitude = latitude;
        Longitude = longitude;
        ContactName = contact;
        ContactPhone = phone;
    }

    public bool Primary { get; private set; }

    internal static CustomerAddress Create(Guid company, Guid customer, string alias, string address, string? reference,
        double? latitude, double? longitude, string? contact, string? phone, bool primary, string? city) => new()
    {
        CompanyId = company, CustomerId = customer, Alias = alias, Address = address, City = city, Reference = reference,
        Latitude = latitude, Longitude = longitude, ContactName = contact, ContactPhone = phone, Primary = primary,
    };
}
