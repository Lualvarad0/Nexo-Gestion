using Nexo.Domain.Common;

namespace Nexo.Domain.Tools;

/// <summary>
/// Estado de una herramienta. Assigned = Prestada; Retired = Dada de baja (se conserva con su historial).
/// Overdue queda por compatibilidad con datos antiguos: hoy «vencida» se calcula (prestada con devolución pasada).
/// </summary>
public enum ToolStatus { Available, Assigned, InField, Maintenance, Overdue, Retired }

public enum LoanDestination { Store, Visit, Vehicle }

/// <summary>Herramienta o equipo de uso interno de la empresa. Nunca se borra: se da de baja.</summary>
public sealed class Tool : TenantEntity
{
    private readonly List<ToolHistoryEntry> _history = [];
    private readonly List<ToolLoan> _loans = [];

    private Tool() { }

    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string Type { get; private set; } = "";
    public ToolStatus Status { get; private set; } = ToolStatus.Available;
    public string Location { get; private set; } = "";
    public Guid? ResponsibleUserId { get; private set; }
    public DateOnly? AssignedFrom { get; private set; }
    public DateOnly? DueOn { get; private set; }
    public DateOnly? NextMaintenanceOn { get; private set; }
    public string? RetiredReason { get; private set; }

    public IReadOnlyList<ToolHistoryEntry> History => _history;
    public IReadOnlyList<ToolLoan> Loans => _loans;

    public bool IsOut => Status is ToolStatus.Assigned or ToolStatus.InField or ToolStatus.Overdue;

    public bool IsOverdue(DateOnly today) => IsOut && DueOn is { } due && due < today;

    public static Tool Create(Guid companyId, string code, string name, string type, ToolStatus status, string location,
        Guid? responsible, DateOnly? from, DateOnly? due)
    {
        var tool = new Tool
        {
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            Type = type.Trim(),
            Status = status,
            Location = location.Trim(),
            ResponsibleUserId = responsible,
            AssignedFrom = from,
            DueOn = due,
        };
        tool.AssignCompany(companyId);
        return tool;
    }

    public void Update(string code, string name, string type, ToolStatus status, string location,
        Guid? responsible, DateOnly? from, DateOnly? due)
    {
        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();
        Type = type.Trim();
        Status = status;
        Location = location.Trim();
        ResponsibleUserId = responsible;
        AssignedFrom = from;
        DueOn = due;
    }

    /// <summary>Edita solo los datos descriptivos (los estados se cambian con préstamos y mantenimientos).</summary>
    public void Describe(string code, string name, string type, string location, DateOnly? nextMaintenance)
    {
        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();
        Type = type.Trim();
        Location = location.Trim();
        NextMaintenanceOn = nextMaintenance;
    }

    public Result Lend(Guid userId, string userName, LoanDestination destination, DateOnly? dueOn, DateOnly today, Guid by)
    {
        if (Status != ToolStatus.Available)
            return Error.Conflict("tool.not_available", "La herramienta no está disponible para prestar.");
        if (dueOn is { } due && due < today)
            return Error.Validation("tool.due_past", "La fecha de devolución no puede estar en el pasado.");
        Status = destination == LoanDestination.Visit ? ToolStatus.InField : ToolStatus.Assigned;
        ResponsibleUserId = userId;
        AssignedFrom = today;
        DueOn = dueOn;
        Location = DestinationLabel(destination);
        _loans.Add(new ToolLoan(CompanyId, userId, destination, today, dueOn, by));
        AddHistory(today, $"Prestada a {userName} ({DestinationLabel(destination).ToLowerInvariant()})" +
                          (dueOn is { } d ? $", devolver el {d:dd/MM/yyyy}." : "."));
        return Result.Success();
    }

    public Result Return(string condition, string? notes, DateOnly today)
    {
        if (!IsOut) return Error.Conflict("tool.not_out", "La herramienta no está prestada.");
        _loans.LastOrDefault(l => l.ReturnedOn is null)?.Close(today, condition, notes);
        Status = ToolStatus.Available;
        ResponsibleUserId = null;
        AssignedFrom = null;
        DueOn = null;
        Location = "Bodega";
        AddHistory(today, $"Devuelta en estado «{condition.Trim()}»." + (string.IsNullOrWhiteSpace(notes) ? "" : $" {notes.Trim()}"));
        return Result.Success();
    }

    public Result SendToMaintenance(string? notes, DateOnly today)
    {
        if (Status is ToolStatus.Maintenance or ToolStatus.Retired)
            return Error.Conflict("tool.maintenance_invalid", "La herramienta no se puede enviar a mantenimiento ahora.");
        if (IsOut) return Error.Conflict("tool.is_out", "Primero recibe la devolución de la herramienta.");
        Status = ToolStatus.Maintenance;
        AddHistory(today, "Enviada a mantenimiento." + (string.IsNullOrWhiteSpace(notes) ? "" : $" {notes.Trim()}"));
        return Result.Success();
    }

    public Result ReceiveFromMaintenance(DateOnly? nextMaintenance, DateOnly today)
    {
        if (Status != ToolStatus.Maintenance) return Error.Conflict("tool.not_in_maintenance", "La herramienta no está en mantenimiento.");
        Status = ToolStatus.Available;
        NextMaintenanceOn = nextMaintenance;
        Location = "Bodega";
        AddHistory(today, "Recibida de mantenimiento." + (nextMaintenance is { } n ? $" Próximo: {n:dd/MM/yyyy}." : ""));
        return Result.Success();
    }

    public Result Retire(string reason, DateOnly today)
    {
        if (Status == ToolStatus.Retired) return Error.Conflict("tool.retired", "La herramienta ya está dada de baja.");
        if (IsOut) return Error.Conflict("tool.is_out", "Primero recibe la devolución de la herramienta.");
        if (string.IsNullOrWhiteSpace(reason)) return Error.Validation("tool.reason_required", "Escribe el motivo de la baja.");
        Status = ToolStatus.Retired;
        RetiredReason = reason.Trim();
        AddHistory(today, $"Dada de baja: {RetiredReason}");
        return Result.Success();
    }

    public void AddHistory(DateOnly on, string description) =>
        _history.Add(new ToolHistoryEntry(CompanyId, on, description));

    public static string DestinationLabel(LoanDestination destination) => destination switch
    {
        LoanDestination.Store => "Tienda",
        LoanDestination.Visit => "Visita",
        _ => "Vehículo",
    };
}

public sealed class ToolHistoryEntry : Entity, ITenantEntity
{
    private ToolHistoryEntry() { }

    internal ToolHistoryEntry(Guid companyId, DateOnly on, string description)
    {
        CompanyId = companyId;
        On = on;
        Description = description;
    }

    public Guid CompanyId { get; private set; }
    public DateOnly On { get; private set; }
    public string Description { get; private set; } = "";
}

/// <summary>Préstamo de una herramienta a un colaborador.</summary>
public sealed class ToolLoan : Entity, ITenantEntity
{
    private ToolLoan() { }

    internal ToolLoan(Guid companyId, Guid userId, LoanDestination destination, DateOnly from, DateOnly? dueOn, Guid by)
    {
        CompanyId = companyId;
        UserId = userId;
        Destination = destination;
        From = from;
        DueOn = dueOn;
        LentByUserId = by;
    }

    public Guid CompanyId { get; private set; }
    public Guid UserId { get; private set; }
    public LoanDestination Destination { get; private set; }
    public DateOnly From { get; private set; }
    public DateOnly? DueOn { get; private set; }
    public DateOnly? ReturnedOn { get; private set; }
    public string? ReturnCondition { get; private set; }
    public string? Notes { get; private set; }
    public Guid LentByUserId { get; private set; }

    internal void Close(DateOnly on, string condition, string? notes)
    {
        ReturnedOn = on;
        ReturnCondition = condition.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
    }
}
