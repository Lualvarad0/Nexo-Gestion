using System.Text.Json;
using Nexo.Domain.Common;

namespace Nexo.Domain.Visits;

public sealed record VisitVerification(string Text, bool Ok);
public sealed record VisitChecklist(string[] Checks, bool Speed);
public sealed record VisitFieldReport(string Work, VisitVerification[] Checks, string? Speed, decimal Paid,
    string? Payment, string? SignedBy, string? Absence, DateTimeOffset CreatedAt, string? SignerId = null);

public sealed partial class Visit
{
    private readonly List<VisitEvent> _events = [];
    public IReadOnlyList<VisitEvent> Events => _events;
    public Guid? ServiceOrderId { get; private set; }
    public int DurationMinutes { get; private set; } = 60;
    public string? Reference { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public string? ContactName { get; private set; }
    public string? ContactPhone { get; private set; }
    public decimal CollectBalance { get; private set; }
    public DateTimeOffset? DepartedAt { get; private set; }
    public DateTimeOffset? ArrivedAt { get; private set; }
    public string? FieldReportJson { get; private set; }
    public string? OnSiteWorkJson { get; private set; }
    public bool OnSiteReminder { get; private set; }
    public DateTimeOffset? OnSiteConfirmedAt { get; private set; }

    public void SetOnSiteWork(string type, IReadOnlyDictionary<string, string> fields, bool reminder)
    {
        OnSiteWorkJson = JsonSerializer.Serialize(new { Type = type, Fields = fields });
        OnSiteReminder = reminder;
    }

    public uint RowVersion { get; private set; }

    public void SetFieldDetails(int duration, string? reference, string? contact, string? phone, decimal balance, Guid? orderId = null)
    {
        DurationMinutes = duration;
        Reference = reference?.Trim();
        ContactName = contact?.Trim();
        ContactPhone = phone?.Trim();
        CollectBalance = balance;
        ServiceOrderId = orderId;
    }

    public void UpdateFieldSchedule(string address, string type, string description, DateOnly date, TimeOnly time, Guid assignee)
    {
        Address = address.Trim();
        VisitType = type;
        Reason = description.Trim();
        Date = date;
        Time = time;
        AssignedUserId = assignee;
    }

    public Common.Result Depart(DateTimeOffset now, Guid actor)
    {
        if (Status is not (VisitStatus.Pending or VisitStatus.Rescheduled))
            return Error.Conflict("visit.departure", "Solo puedes salir hacia una visita pendiente.");
        DepartedAt = now;
        RecordFieldEvent(VisitStatus.Traveling, now, actor);
        return Common.Result.Success();
    }

    public Common.Result Arrive(DateTimeOffset now, Guid actor, double? latitude, double? longitude)
    {
        if (Status != VisitStatus.Traveling) return Error.Conflict("visit.arrival", "Registra la salida antes de marcar la llegada.");
        if (latitude.HasValue != longitude.HasValue || latitude is < -90 or > 90 || longitude is < -180 or > 180)
            return Error.Validation("visit.coordinates", "La ubicación no es válida.");
        if (latitude.HasValue) { Latitude = latitude; Longitude = longitude; }
        ArrivedAt = StartedAt = now;
        RecordFieldEvent(VisitStatus.Started, now, actor);
        return Common.Result.Success();
    }

    public Common.Result FinishField(VisitFieldReport report, IReadOnlyList<VisitAttachment> files, DateTimeOffset now, Guid actor)
    {
        if (Status != VisitStatus.Started)
            return Error.Conflict("visit.finish", "Registra la llegada antes de finalizar la visita.");
        if (string.IsNullOrWhiteSpace(report.Work) || report.Work.Length > 1000)
            return Error.Validation("visit.work", "Describe el trabajo realizado en hasta 1000 caracteres.");
        if (report.Paid < 0 || report.Paid > CollectBalance)
            return Error.Validation("visit.payment", "El monto cobrado no puede superar el saldo.");
        if (string.IsNullOrWhiteSpace(report.Absence) && (string.IsNullOrWhiteSpace(report.SignedBy) || files.Count(f => f.IsSignature) != 1))
            return Error.Validation("visit.signature", "Registra la firma y el nombre o explica la ausencia del cliente.");
        Result = report.Work;
        CompletedAt = now;
        FieldReportJson = JsonSerializer.Serialize(report);
        _attachments.AddRange(files);
        RecordFieldEvent(VisitStatus.Done, now, actor);
        return Common.Result.Success();
    }

    public void RecordFieldEvent(VisitStatus target, DateTimeOffset at, Guid by, string? comment = null, VisitStatus? from = null)
    {
        _events.Add(new VisitEvent(CompanyId, from ?? Status, target, at, by, comment));
        Status = target;
    }

    public void SetPlannedLocation(double? latitude, double? longitude)
    {
        Latitude = latitude;
        Longitude = longitude;
    }

    public void ResetFieldTimes() { DepartedAt = null; ArrivedAt = null; }
}

public sealed class VisitEvent : Entity, ITenantEntity
{
    private VisitEvent() { }
    internal VisitEvent(Guid company, VisitStatus from, VisitStatus to, DateTimeOffset at, Guid user, string? comment)
    {
        CompanyId = company; PreviousStatus = from; CurrentStatus = to; At = at; UserId = user; Comment = comment;
    }
    public Guid CompanyId { get; private set; }
    public VisitStatus PreviousStatus { get; private set; }
    public VisitStatus CurrentStatus { get; private set; }
    public DateTimeOffset At { get; private set; }
    public Guid UserId { get; private set; }
    public string? Comment { get; private set; }
}

public sealed partial class VisitAttachment
{
    public string? Mime { get; private set; }
    /// <summary>Nulo si solo se registró el nombre o si el archivo ya está en S3, en <see cref="StorageKey"/>.</summary>
    public byte[]? Content { get; private set; }
    public string? StorageKey { get; private set; }
    public int Bytes { get; private set; }
    public bool IsSignature { get; private set; }

    public static VisitAttachment FieldFile(Guid company, string name, string mime, byte[] bytes, bool signature, DateTimeOffset at, Guid actor)
        => new(company, name, at, actor) { Mime = mime, Content = bytes, Bytes = bytes.Length, IsSignature = signature };
}
