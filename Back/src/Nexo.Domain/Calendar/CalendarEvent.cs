using Nexo.Domain.Common;

namespace Nexo.Domain.Calendar;

public enum EventType { InternalMeeting, InPersonMeeting, VirtualMeeting, CompanyEvent, Holiday }

public enum EventStatus { Scheduled, Cancelled }

/// <summary>
/// Evento propio del calendario: reuniones, eventos fijos de la empresa y festivos. Los eventos fijos y festivos bloquean
/// la agenda de todos; las visitas, recepciones y retiros se muestran en el calendario pero viven en sus módulos.
/// </summary>
public sealed class CalendarEvent : TenantEntity
{
    private readonly List<EventParticipant> _participants = [];
    private readonly List<EventGuest> _guests = [];

    private CalendarEvent() { }

    public int Number { get; private set; }
    public string Title { get; private set; } = "";
    public EventType Type { get; private set; }
    public DateOnly Date { get; private set; }
    public TimeOnly Start { get; private set; }
    public TimeOnly End { get; private set; }
    public bool AllDay { get; private set; }
    public Guid ResponsibleUserId { get; private set; }
    public Guid? BranchId { get; private set; }
    public Guid? CustomerId { get; private set; }
    public string? Resource { get; private set; }
    public string? Platform { get; private set; }
    public string? Link { get; private set; }
    public string? PlaceAddress { get; private set; }
    public string? PlaceCity { get; private set; }
    public string? PlaceReference { get; private set; }
    public string? Notes { get; private set; }
    public EventStatus Status { get; private set; } = EventStatus.Scheduled;
    public string? CancelReason { get; private set; }
    public IReadOnlyList<EventParticipant> Participants => _participants;
    public IReadOnlyList<EventGuest> Guests => _guests;

    public string Code => $"E-{Number}";

    /// <summary>Eventos fijos de empresa y festivos: bloquean la agenda de todo el personal.</summary>
    public bool BlocksEveryone => Type is EventType.CompanyEvent or EventType.Holiday;

    public static Result<CalendarEvent> Create(Guid companyId, int number, EventDetails details)
    {
        var e = new CalendarEvent { Number = number };
        e.AssignCompany(companyId);
        var applied = e.Apply(details);
        return applied.IsFailure ? applied.Error! : e;
    }

    public Common.Result Update(EventDetails details)
    {
        if (Status == EventStatus.Cancelled) return Error.Conflict("event.cancelled", "El evento está cancelado.");
        return Apply(details);
    }

    public Common.Result Cancel(string? reason)
    {
        if (Status == EventStatus.Cancelled) return Error.Conflict("event.cancelled", "El evento ya está cancelado.");
        Status = EventStatus.Cancelled;
        CancelReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        return Common.Result.Success();
    }

    private Common.Result Apply(EventDetails d)
    {
        if (string.IsNullOrWhiteSpace(d.Title)) return Error.Validation("event.title_required", "Escribe el título del evento.");
        if (!d.AllDay && d.End <= d.Start) return Error.Validation("event.time_range", "La hora de fin debe ser posterior a la de inicio.");
        if (d.Type == EventType.VirtualMeeting && string.IsNullOrWhiteSpace(d.Link))
            return Error.Validation("event.link_required", "Una reunión virtual necesita el enlace de la reunión.");
        Title = d.Title.Trim();
        Type = d.Type;
        Date = d.Date;
        AllDay = d.AllDay || d.Type == EventType.Holiday;
        Start = AllDay ? TimeOnly.MinValue : d.Start;
        End = AllDay ? new TimeOnly(23, 59) : d.End;
        ResponsibleUserId = d.ResponsibleUserId;
        BranchId = d.BranchId;
        CustomerId = d.CustomerId;
        Resource = Clean(d.Resource);
        Platform = d.Type == EventType.VirtualMeeting ? Clean(d.Platform) : null;
        Link = d.Type == EventType.VirtualMeeting ? Clean(d.Link) : null;
        PlaceAddress = Clean(d.PlaceAddress);
        PlaceCity = Clean(d.PlaceCity);
        PlaceReference = Clean(d.PlaceReference);
        Notes = Clean(d.Notes);
        _participants.RemoveAll(p => !d.Participants.Contains(p.UserId));
        foreach (var id in d.Participants.Distinct().Where(id => id != ResponsibleUserId && _participants.All(p => p.UserId != id)))
            _participants.Add(new EventParticipant(CompanyId, id));
        _participants.RemoveAll(p => p.UserId == ResponsibleUserId);
        _guests.Clear();
        foreach (var (name, email) in d.Guests.Where(g => !string.IsNullOrWhiteSpace(g.Email)).DistinctBy(g => g.Email.Trim().ToLowerInvariant()))
            _guests.Add(new EventGuest(CompanyId, name.Trim(), email.Trim().ToLowerInvariant()));
        return Common.Result.Success();
    }

    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}

public sealed record EventDetails(
    string Title, EventType Type, DateOnly Date, TimeOnly Start, TimeOnly End, bool AllDay, Guid ResponsibleUserId,
    IReadOnlyCollection<Guid> Participants, IReadOnlyCollection<(string Name, string Email)> Guests, Guid? BranchId, Guid? CustomerId,
    string? Resource, string? Platform, string? Link, string? PlaceAddress, string? PlaceCity, string? PlaceReference, string? Notes);

public sealed class EventParticipant : Entity, ITenantEntity
{
    private EventParticipant() { }

    internal EventParticipant(Guid companyId, Guid userId)
    {
        CompanyId = companyId;
        UserId = userId;
    }

    public Guid CompanyId { get; private set; }
    public Guid UserId { get; private set; }
}

/// <summary>Invitado externo (cliente o proveedor) que recibe la invitación por correo.</summary>
public sealed class EventGuest : Entity, ITenantEntity
{
    private EventGuest() { }

    internal EventGuest(Guid companyId, string name, string email)
    {
        CompanyId = companyId;
        Name = name;
        Email = email;
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; } = "";
    public string Email { get; private set; } = "";
}
