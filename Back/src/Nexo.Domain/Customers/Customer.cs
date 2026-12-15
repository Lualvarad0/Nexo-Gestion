using Nexo.Domain.Common;

namespace Nexo.Domain.Customers;

public enum PersonType { Natural, Legal }

public enum CompanySize { None, Micro, Small, Medium, Large }

public enum CustomerSegment { Regular, New, Inactive }

/// <summary>
/// Cliente de la empresa. Las clasificaciones son independientes y se combinan: tipo de persona, tamaño de empresa,
/// relación comercial (configurable por la empresa) y segmento.
/// </summary>
public sealed partial class Customer : TenantEntity
{
    public const string DefaultRelationship = "Cliente final";

    private readonly List<CustomerNote> _notes = [];

    private Customer() { }

    public string Name { get; private set; } = "";
    public string IdNumber { get; private set; } = "";
    public PersonType PersonType { get; private set; }
    public CompanySize Size { get; private set; }
    public string Relationship { get; private set; } = DefaultRelationship;
    public CustomerSegment Segment { get; private set; } = CustomerSegment.New;
    public string? City { get; private set; }
    public string? Address { get; private set; }
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? ContactName { get; private set; }
    public IReadOnlyList<CustomerNote> Notes => _notes;
    public string DirectoryNotes { get; private set; } = "";

    public void SetDirectoryNotes(string content) => DirectoryNotes = content;

    public static Customer Create(string name, string idNumber, PersonType personType, string? city, string? address,
        string? phone, string? email, string? contactName)
    {
        var customer = new Customer { PersonType = personType };
        customer.UpdateContact(name, idNumber, city, address, phone, email, contactName);
        return customer;
    }

    public void UpdateContact(string name, string idNumber, string? city, string? address, string? phone, string? email, string? contactName)
    {
        if (idNumber.Trim() == CustomerIdentification.FinalNumber)
        {
            SetPerson("Consumidor final", null, null, IdentificationType.ConsumidorFinal, idNumber);
            City = Address = Phone = Mobile = Landline = Email = ContactName = null;
            return;
        }
        if (Name != name.Trim())
        {
            Name = name.Trim();
            SplitName();
        }
        if (IdNumber != idNumber.Trim())
        {
            IdNumber = idNumber.Trim();
            IdentificationType = CustomerIdentification.Infer(IdNumber);
        }
        City = Clean(city);
        Address = Clean(address);
        if (Phone != Clean(phone))
        {
            Phone = Clean(phone);
            Mobile = NormalizeMobile(Phone);
            Landline = Mobile == null ? Phone : null;
        }
        Email = Clean(email)?.ToLowerInvariant();
        ContactName = Clean(contactName);
    }

    /// <summary>Una persona natural no tiene tamaño de empresa.</summary>
    public void Classify(PersonType personType, CompanySize size, string relationship, CustomerSegment segment)
    {
        if (IdentificationType == IdentificationType.ConsumidorFinal) personType = PersonType.Natural;
        if (PersonType != personType)
        {
            PersonType = personType;
            SplitName();
        }
        Size = personType == PersonType.Natural ? CompanySize.None : size;
        Relationship = string.IsNullOrWhiteSpace(relationship) ? DefaultRelationship : relationship.Trim();
        Segment = segment;
    }

    public Result AddNote(string text, Guid by, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(text)) return Error.Validation("customer.note_required", "Escribe la nota.");
        _notes.Add(new CustomerNote(CompanyId, text.Trim(), now, by));
        return Result.Success();
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) || value.Trim() == "—" ? null : value.Trim();
}

public sealed class CustomerNote : Entity, ITenantEntity
{
    private CustomerNote() { }

    internal CustomerNote(Guid companyId, string text, DateTimeOffset at, Guid by)
    {
        CompanyId = companyId;
        Text = text;
        At = at;
        ByUserId = by;
    }

    public Guid CompanyId { get; private set; }
    public string Text { get; private set; } = "";
    public DateTimeOffset At { get; private set; }
    public Guid ByUserId { get; private set; }
}

/// <summary>Relación comercial configurable por la empresa (ej.: Cliente final, Distribuidor, Instalador aliado).</summary>
public sealed class CustomerRelationship : TenantEntity
{
    public static readonly string[] Defaults = ["Cliente final", "Distribuidor", "Instalador aliado"];

    private CustomerRelationship() { }

    public string Name { get; private set; } = "";

    public static CustomerRelationship Create(string name) => new() { Name = name.Trim() };
}

public enum FollowUpStatus { Pending, Done }

/// <summary>Tarea comercial con responsable y fecha. Vence si sigue pendiente después de la fecha.</summary>
public sealed class FollowUp : TenantEntity
{
    private FollowUp() { }

    public int Number { get; private set; }
    public Guid CustomerId { get; private set; }
    public string Description { get; private set; } = "";
    public Guid ResponsibleUserId { get; private set; }
    public DateOnly DueOn { get; private set; }
    public string Origin { get; private set; } = "Manual";
    public FollowUpStatus Status { get; private set; } = FollowUpStatus.Pending;
    public DateTimeOffset? CompletedAt { get; private set; }
    public Guid? CompletedByUserId { get; private set; }

    public string Code => $"SG-{Number:D3}";

    public bool IsOverdue(DateOnly today) => Status == FollowUpStatus.Pending && DueOn < today;

    public static FollowUp Create(Guid companyId, int number, Guid customerId, string description, Guid responsible, DateOnly dueOn, string origin)
    {
        var followUp = new FollowUp
        {
            Number = number,
            CustomerId = customerId,
            Description = description.Trim(),
            ResponsibleUserId = responsible,
            DueOn = dueOn,
            Origin = string.IsNullOrWhiteSpace(origin) ? "Manual" : origin.Trim(),
        };
        followUp.AssignCompany(companyId);
        return followUp;
    }

    public Result Complete(Guid by, DateTimeOffset now)
    {
        if (Status == FollowUpStatus.Done) return Error.Conflict("followup.done", "El seguimiento ya estaba realizado.");
        Status = FollowUpStatus.Done;
        CompletedAt = now;
        CompletedByUserId = by;
        return Result.Success();
    }
}
