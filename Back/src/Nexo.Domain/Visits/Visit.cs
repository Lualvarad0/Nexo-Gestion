using Nexo.Domain.Common;

namespace Nexo.Domain.Visits;

public enum VisitStatus { Pending, Started, Done, Rescheduled, Cancelled, Traveling }

/// <summary>
/// Visita a un cliente asignada a un colaborador. La persona asignada la inicia y la cierra desde el celular con el
/// resultado; la oficina puede reprogramarla o cancelarla.
/// </summary>
public sealed partial class Visit : TenantEntity
{
    private readonly List<VisitNote> _notes = [];
    private readonly List<VisitAttachment> _attachments = [];

    private Visit() { }

    public int Number { get; private set; }
    public Guid CustomerId { get; private set; }
    public string Address { get; private set; } = "";
    public string City { get; private set; } = "";
    public string Province { get; private set; } = "";
    public string? VisitType { get; private set; }
    public string Reason { get; private set; } = "";
    public Guid AssignedUserId { get; private set; }
    public DateOnly Date { get; private set; }
    public TimeOnly Time { get; private set; }
    public VisitStatus Status { get; private set; } = VisitStatus.Pending;
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public string? Result { get; private set; }
    public string? NextAction { get; private set; }
    public IReadOnlyList<VisitNote> Notes => _notes;
    public IReadOnlyList<VisitAttachment> Attachments => _attachments;

    public string Code => $"V-{Number:D3}";
    public bool IsOpen => Status is VisitStatus.Pending or VisitStatus.Traveling or VisitStatus.Started or VisitStatus.Rescheduled;

    public static Result<Visit> Create(Guid companyId, int number, Guid customerId, string address, string city, string province, string reason,
        Guid assignedTo, DateOnly date, TimeOnly time, string? visitType = null)
    {
        if (string.IsNullOrWhiteSpace(reason)) return Error.Validation("visit.reason_required", "Escribe el motivo de la visita.");
        var visit = new Visit
        {
            Number = number,
            CustomerId = customerId,
            Address = address.Trim(),
            City = city.Trim(),
            Province = province.Trim(),
            Reason = reason.Trim(),
            VisitType = string.IsNullOrWhiteSpace(visitType) ? null : visitType.Trim(),
            AssignedUserId = assignedTo,
            Date = date,
            Time = time,
        };
        visit.AssignCompany(companyId);
        return visit;
    }

    public Common.Result Start(DateTimeOffset at)
    {
        if (Status is not (VisitStatus.Pending or VisitStatus.Rescheduled))
            return Error.Conflict("visit.not_pending", "Solo se puede iniciar una visita pendiente.");
        Status = VisitStatus.Started;
        StartedAt = at;
        return Common.Result.Success();
    }

    /// <summary>Guarda el avance sin cambiar el estado (resultado parcial, próxima acción y nota).</summary>
    public Common.Result SaveProgress(string? result, string? nextAction, string? note, DateTimeOffset at, Guid by)
    {
        if (!IsOpen && Status != VisitStatus.Done) return Error.Conflict("visit.closed", "La visita está cancelada.");
        if (!string.IsNullOrWhiteSpace(result)) Result = result.Trim();
        if (nextAction is not null) NextAction = string.IsNullOrWhiteSpace(nextAction) ? null : nextAction.Trim();
        if (!string.IsNullOrWhiteSpace(note)) _notes.Add(new VisitNote(CompanyId, note.Trim(), at, by));
        return Common.Result.Success();
    }

    public Common.Result Complete(string result, string? nextAction, string? note, DateTimeOffset at, Guid by)
    {
        if (!IsOpen) return Error.Conflict("visit.closed", "La visita ya está cerrada.");
        if (string.IsNullOrWhiteSpace(result)) return Error.Validation("visit.result_required", "Escribe el resultado de la visita.");
        SaveProgress(result, nextAction, note, at, by);
        StartedAt ??= at;
        Status = VisitStatus.Done;
        CompletedAt = at;
        return Common.Result.Success();
    }

    public Common.Result Reschedule(DateOnly date, TimeOnly time, string? reason, DateTimeOffset at, Guid by)
    {
        if (!IsOpen) return Error.Conflict("visit.closed", "La visita ya está cerrada.");
        var previous = $"{Date:dd/MM/yyyy} {Time:HH\\:mm}";
        Date = date;
        Time = time;
        Status = VisitStatus.Rescheduled;
        StartedAt = null;
        _notes.Add(new VisitNote(CompanyId, $"Reprogramada desde {previous}" + (string.IsNullOrWhiteSpace(reason) ? "." : $": {reason.Trim()}"), at, by));
        return Common.Result.Success();
    }

    public Common.Result Cancel(string reason, DateTimeOffset at, Guid by)
    {
        if (!IsOpen) return Error.Conflict("visit.closed", "La visita ya está cerrada.");
        if (string.IsNullOrWhiteSpace(reason)) return Error.Validation("visit.cancel_reason", "Indica por qué se cancela.");
        Status = VisitStatus.Cancelled;
        Result = reason.Trim();
        CompletedAt = at;
        _notes.Add(new VisitNote(CompanyId, $"Cancelada: {reason.Trim()}", at, by));
        return Common.Result.Success();
    }

    public Common.Result AddAttachment(string fileName, DateTimeOffset at, Guid by)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return Error.Validation("visit.file_required", "Elige un archivo.");
        _attachments.Add(new VisitAttachment(CompanyId, fileName.Trim(), at, by));
        return Common.Result.Success();
    }
}

public sealed class VisitNote : Entity, ITenantEntity
{
    private VisitNote() { }

    internal VisitNote(Guid companyId, string text, DateTimeOffset at, Guid by)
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

/// <summary>Foto o documento de la visita (por ahora se registra el nombre; el almacenamiento de archivos llega después).</summary>
public sealed partial class VisitAttachment : Entity, ITenantEntity
{
    private VisitAttachment() { }

    internal VisitAttachment(Guid companyId, string fileName, DateTimeOffset at, Guid by)
    {
        CompanyId = companyId;
        FileName = fileName;
        At = at;
        ByUserId = by;
    }

    public Guid CompanyId { get; private set; }
    public string FileName { get; private set; } = "";
    public DateTimeOffset At { get; private set; }
    public Guid ByUserId { get; private set; }
}
