using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Customers;
using Nexo.Domain.Identity;

namespace Nexo.Application.Customers;

public sealed record ProfileAddress(Guid? Id, string? Alias, string? Address, string? City, string? Reference,
    double? Latitude, double? Longitude, string? ContactName, string? ContactPhone)
{
    public bool Valid => Alias?.Length is not > 80 && Address?.Length is not > 250 && City?.Length is not > 80 &&
        Reference?.Length is not > 200 && ContactName?.Length is not > 120 && ContactPhone?.Length is not > 40 &&
        ((Latitude == null && Longitude == null) || (Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180));
    public static ProfileAddress From(CustomerAddress a) => new(a.Id,a.Alias,a.Address,a.City,a.Reference,a.Latitude,a.Longitude,a.ContactName,a.ContactPhone);
}
public sealed record ProfileContact(string Name, CustomerContactRole Role, string? Mobile, string? Email);
public sealed record ProfileData(bool Company, IdentificationType Type, string Number, string? FirstNames, string? LastNames,
    DateOnly? BirthDate, string? LegalName, string? TradeName, TaxpayerType TaxpayerType, string? Mobile, string? Landline,
    string? Email, bool AcceptsWhatsApp, bool PrefersCall, ProfileContact[] Contacts, ProfileAddress Main,
    ProfileAddress[] Branches, CustomerTerms Terms, int? CreditDays, string PriceList, string? BillingEmail, string[] Tags,
    string? Source, Guid? SalespersonId, string? Notes);
public sealed record ProfileSaved(Guid Id, string Name, string IdNumber, string? Phone, bool Incomplete);

public sealed record ConsentAnswer(bool Accepted, Guid? OrderId, Guid? VisitId);
public sealed record QuickCustomer(bool Company, string Name, string Mobile, string? Number);
public sealed record MissingFields(bool Company, IdentificationType Type, bool Number, bool Name, bool Mobile, bool Email, bool Address);
public sealed record CompleteCustomer(IdentificationType Type, string? Number, string? Name, string? Mobile, string? Email, string? Address);

public sealed class CustomerProfiles(IAppDbContext db, ITenantContext tenant, ICurrentUser actor, IUserDirectory users, TimeProvider clock)
{
    public async Task<Result<Done>> Answer(Guid id, ConsentAnswer answer, CancellationToken ct)
    {
        if (tenant.CompanyId is not Guid company || actor.UserId is not Guid user) return Guard.NoCompany;
        var allowed = answer.OrderId is Guid order && actor.HasPermission(Module.Service, PermissionAction.View) &&
            await db.ServiceOrders.AnyAsync(o => o.CompanyId == company && o.Id == order && o.CustomerId == id, ct)
            || answer.VisitId is Guid visit && actor.HasPermission(Module.Visits, PermissionAction.View) &&
            await db.Visits.AnyAsync(v => v.CompanyId == company && v.Id == visit && v.CustomerId == id &&
                (actor.Role != CompanyRole.Technician || v.AssignedUserId == user), ct);
        if (!allowed) return Error.Forbidden("customer.consent", "No puedes registrar esta respuesta.");
        var c = await Customers.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (c == null) return CustomerShared.NotFound;
        if (!c.AnswerWhatsApp(answer.Accepted, user, clock.GetUtcNow()))
            return Error.Conflict("customer.answered", "La respuesta ya está registrada. Puedes cambiarla desde la ficha.");
        await db.SaveChangesAsync(ct);
        return new Done();
    }

    public async Task<Result<ProfileSaved>> Quick(QuickCustomer p, CancellationToken ct)
    {
        if(tenant.CompanyId is not Guid company) return Guard.NoCompany;
        var number=p.Number?.Trim()??"";
        var type=p.Company ? IdentificationType.Ruc : number.Length==13 ? IdentificationType.RucNatural : IdentificationType.Cedula;
        if(string.IsNullOrWhiteSpace(p.Name)||p.Name.Length>160||Customer.NormalizeMobile(p.Mobile)==null)
            return Error.Validation("customer.quick","Escribe el nombre y un celular válido.");
        if(number.Length!=0 && !CustomerIdentification.Check(type,number).Valid)
            return Error.Validation("customer.document","Revisa la identificación.");
        if(number.Length!=0 && await Customers.AnyAsync(x=>x.IdNumber==number,ct))
            return Error.Conflict("customer.exists","Ya existe un cliente con esa identificación.");
        var c=Customer.Create(p.Name,number,p.Company?PersonType.Legal:PersonType.Natural,null,null,p.Mobile,null,null);
        c.AssignCompany(company);
        if(p.Company)c.SetCompany(p.Name,null,TaxpayerType.Sociedad,type,number);
        db.Customers.Add(c);
        await db.SaveChangesAsync(ct);
        return new ProfileSaved(c.Id,c.Name,c.IdNumber,c.Phone,c.Incomplete);
    }

    private static MissingFields Missing(Customer c)
    {
        var final=c.IdentificationType==IdentificationType.ConsumidorFinal;
        return new(c.PersonType==PersonType.Legal,c.IdentificationType,
            !final && !CustomerIdentification.Check(c.IdentificationType,c.IdNumber).Valid,
            !final && c.MissingInvoiceName,!final && string.IsNullOrWhiteSpace(c.Mobile),
            !final && string.IsNullOrWhiteSpace(c.Email),!final && string.IsNullOrWhiteSpace(c.Address));
    }

    public async Task<Result<MissingFields>> Missing(Guid id,CancellationToken ct)
    {
        var c=await Customers.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(c==null)return CustomerShared.NotFound;
        return Missing(c);
    }

    public async Task<Result<ProfileSaved>> Complete(Guid id,CompleteCustomer data,CancellationToken ct)
    {
        var c=await Customers.Include(x=>x.SiteAddresses).SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(c==null)return CustomerShared.NotFound;
        var missing=Missing(c);
        var number=missing.Number?data.Number?.Trim()??"":c.IdNumber;
        var type=missing.Number?data.Type:c.IdentificationType;
        var name=missing.Name?data.Name?.Trim():c.Name;
        var mobile=missing.Mobile?Customer.NormalizeMobile(data.Mobile):c.Mobile;
        var email=missing.Email?data.Email?.Trim():c.Email;
        var address=missing.Address?data.Address?.Trim():c.Address;
        if(type==IdentificationType.ConsumidorFinal || !Enum.IsDefined(type) || missing.Company!=(type is IdentificationType.Exterior or IdentificationType.Ruc)
            || !CustomerIdentification.Check(type,number).Valid || string.IsNullOrWhiteSpace(name) || name.Length>160 ||
            mobile==null || string.IsNullOrWhiteSpace(email) || BadEmail(email) || string.IsNullOrWhiteSpace(address) || address.Length>250)
            return Error.Validation("customer.missing","Revisa los datos para la factura.");
        if(missing.Number && await Customers.AnyAsync(x=>x.Id!=id && x.IdNumber==number,ct))
            return Error.Conflict("customer.exists","Ya existe un cliente con esta identificación.");
        c.CompleteInvoice(name,number,type,mobile,email,address);
        await db.SaveChangesAsync(ct);
        return new ProfileSaved(c.Id,c.Name,c.IdNumber,c.Phone,c.Incomplete);
    }

    private IQueryable<Customer> Customers => db.Customers.Where(x => x.CompanyId == tenant.CompanyId);
    private IQueryable<Guid> Team => db.Memberships.Where(x => x.CompanyId == tenant.CompanyId &&
        x.Status == MembershipStatus.Active).Select(x => x.UserId);

    public async Task<object> Sellers(CancellationToken ct)
    {
        var people = await users.GetAsync(await Team.ToListAsync(ct), ct);
        return people.Select(x => new { id = x.Key, name = x.Value.FullName }).OrderBy(x => x.name);
    }

    public async Task<Result<ProfileData>> Get(Guid id, CancellationToken ct)
    {
        var c = await Customers.AsNoTracking().Include(x=>x.SiteAddresses).Include(x=>x.Contacts)
            .SingleOrDefaultAsync(x=>x.Id==id,ct);
        if (c == null) return CustomerShared.NotFound;
        var primary = c.SiteAddresses.FirstOrDefault(a=>a.Primary);
        var main = primary == null ? new ProfileAddress(null,"Principal",c.Address,c.City,null,null,null,null,null) : ProfileAddress.From(primary);
        return new ProfileData(c.PersonType==PersonType.Legal,c.IdentificationType,c.IdNumber,c.FirstNames,c.LastNames,
            c.BirthDate,c.LegalName,c.TradeName,c.TaxpayerType??TaxpayerType.Sociedad,c.Mobile,c.Landline,c.Email,
            c.AcceptsWhatsApp,c.PrefersCall,[..c.Contacts.Select(x=>new ProfileContact(x.Name,x.Role,x.Mobile,x.Email))],
            main,[..c.SiteAddresses.Where(a=>!a.Primary).Select(ProfileAddress.From)],c.Terms,c.CreditDays,c.PriceList,
            c.BillingEmail,c.Tags,c.Source,c.SalespersonId,c.DirectoryNotes);
    }

    private static bool BadEmail(string? mail) => !string.IsNullOrWhiteSpace(mail) &&
        (mail.Length>256 || !new EmailAddressAttribute().IsValid(mail));
    private static bool BadPhone(string? phone) => !string.IsNullOrWhiteSpace(phone) && Customer.NormalizeMobile(phone)==null;

    public async Task<Result<ProfileSaved>> Save(Guid? id, ProfileData p, CancellationToken ct)
    {
        if(tenant.CompanyId is not Guid company || actor.UserId is not Guid user) return Guard.NoCompany;
        var number = p.Number?.Trim()??"";
        var final = p.Type==IdentificationType.ConsumidorFinal;
        var name = final ? "Consumidor final" : p.Company ? p.LegalName?.Trim() : $"{p.FirstNames} {p.LastNames}".Trim();
        name ??= "";
        if(name.Length>160 || name.Length==0 && number.Length==0 && string.IsNullOrWhiteSpace(p.Mobile) && string.IsNullOrWhiteSpace(p.Email))
            return Error.Validation("customer.name","Indica un nombre, identificación, celular o correo para reconocer al cliente.");
        if(!Enum.IsDefined(p.Type) || p.Company != (p.Type is IdentificationType.Ruc or IdentificationType.Exterior)
            || (final || number.Length>0) && !CustomerIdentification.Check(p.Type,number).Valid)
            return Error.Validation("customer.number","Revisa el tipo y número de identificación.");
        if(number.Length>0 && !final && await Customers.AnyAsync(c=>c.Id!=id && c.IdNumber==number,ct))
            return Error.Conflict("customer.exists","Ya existe un cliente con esa identificación.");
        if(p.Main==null || !p.Main.Valid || p.Branches==null || p.Contacts==null || p.Tags==null ||
            p.Branches.Any(a=>!a.Valid || string.IsNullOrWhiteSpace(a.Alias) || string.IsNullOrWhiteSpace(a.Address)))
            return Error.Validation("customer.address","Revisa la dirección y el nombre de cada sucursal.");
        if(!Enum.IsDefined(p.Terms) || !Enum.IsDefined(p.TaxpayerType) || p.PriceList?.Length is null or >100 ||
            p.Terms==CustomerTerms.Credito && p.CreditDays is not >0 || p.Notes?.Length>4000 ||
            p.SalespersonId!=null && !await Team.ContainsAsync(p.SalespersonId.Value,ct))
            return Error.Validation("customer.terms","Revisa las condiciones de crédito, las notas y el vendedor.");
        if(BadPhone(p.Mobile) || p.Landline?.Length>40 || BadEmail(p.Email) || BadEmail(p.BillingEmail) ||
            p.Contacts.Any(x=>!Enum.IsDefined(x.Role) || string.IsNullOrWhiteSpace(x.Name) || x.Name.Length>160 || BadPhone(x.Mobile) || BadEmail(x.Email)))
            return Error.Validation("customer.contact","Revisa nombres, celulares y correos de contacto.");
        var c = id==null ? Customer.Create(name,number,p.Company?PersonType.Legal:PersonType.Natural,null,null,null,null,null)
            : await Customers.Include(x=>x.Contacts).Include(x=>x.SiteAddresses).SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(c==null) return CustomerShared.NotFound;
        if(final && id!=null && c.IdentificationType!=IdentificationType.ConsumidorFinal)
            return Error.Validation("customer.final","Usa consumidor final en la venta para conservar los datos de esta ficha.");
        if(!p.Company && DateRules.Check(DateField.Birth,p.BirthDate,clock,c.BirthDate) is { } dateError) return dateError;
        c.AssignCompany(company);
        c.ClearProfileContacts();
        c.UpdateContact(name,number,p.Main.City,p.Main.Address,p.Mobile,p.Email,c.ContactName);
        if(p.Company) c.SetCompany(name,p.TradeName,p.TaxpayerType,p.Type,number);
        else c.SetPerson(p.FirstNames??"",p.LastNames,p.BirthDate,p.Type,number);
        if(!final)
        {
            c.SetPhones(p.Mobile,p.Landline);
            c.SetPreferences(p.AcceptsWhatsApp,p.PrefersCall,user,clock.GetUtcNow());
            c.SetCommercialTerms(p.Terms,p.CreditDays,p.PriceList,p.BillingEmail,p.Tags,p.Source,p.SalespersonId);
            c.SetDirectoryNotes(p.Notes??"");
            if(p.Company) foreach(var x in p.Contacts) c.AddContact(x.Name,x.Role,x.Mobile,x.Email);
            var retained = new HashSet<Guid>();
            foreach(var a in p.Branches.Prepend(p.Main))
            {
                bool primary = ReferenceEquals(a,p.Main);
                if(primary && string.IsNullOrWhiteSpace(a.Address) && string.IsNullOrWhiteSpace(a.Reference) && a.Latitude==null) continue;
                var old = c.SiteAddresses.FirstOrDefault(x=>x.Primary==primary && (primary || x.Id==a.Id));
                if(old==null) old = c.AddSiteAddress(primary?"Principal":a.Alias!,a.Address??"",a.Reference,a.Latitude,a.Longitude,a.ContactName,a.ContactPhone,primary,a.City);
                else old.Revise(a.Alias,a.Address??"",a.City,a.Reference,a.Latitude,a.Longitude,a.ContactName,a.ContactPhone);
                retained.Add(old.Id);
            }
            c.KeepAddresses(retained);
        }
        c.EnsureDisplayName();
        if(id==null) db.Customers.Add(c);
        await db.SaveChangesAsync(ct);
        return new ProfileSaved(c.Id,c.Name,c.IdNumber,c.Phone,c.Incomplete);
    }
}
