namespace Nexo.Domain.Common;

public enum AuditScope
{
    /// <summary>Acción de la administración de la plataforma (superadministrador).</summary>
    Platform,
    /// <summary>Cambio de datos dentro del espacio de una empresa.</summary>
    Company,
}

public enum AuditCategory
{
    Administrative,
    SupportAccess,
    Suspension,
    Reactivation,
    DataChange,
    Security,
}

/// <summary>Registro inmutable de una acción. Nunca se edita ni se borra.</summary>
public sealed class AuditLog : Entity
{
    private AuditLog() { }

    public AuditScope Scope { get; private set; }
    public AuditCategory Category { get; private set; }
    public Guid? CompanyId { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public Guid? UserId { get; private set; }
    public string UserName { get; private set; } = "";
    public string Action { get; private set; } = "";
    public string Description { get; private set; } = "";
    public string? EntityType { get; private set; }
    public string? EntityId { get; private set; }
    public string? Changes { get; private set; }

    public static AuditLog Create(
        AuditScope scope, AuditCategory category, Guid? companyId, DateTimeOffset at, Guid? userId, string userName,
        string action, string description, string? entityType = null, string? entityId = null, string? changes = null) => new()
    {
        Scope = scope,
        Category = category,
        CompanyId = companyId,
        OccurredAt = at,
        UserId = userId,
        UserName = userName,
        Action = action,
        Description = description,
        EntityType = entityType,
        EntityId = entityId,
        Changes = changes,
    };
}
