using System.Text.Json;

namespace Nexo.Domain.Common;

public enum AuditScope
{
    /// <summary>Acción de la administración de la plataforma (superadministrador) o de seguridad.</summary>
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
    System,
}

/// <summary>Un campo antes y después del cambio. Los campos secretos se guardan enmascarados.</summary>
public sealed record AuditChange(string Field, string? Before, string? After);

/// <summary>Detalle opcional de un registro. La IP, el dispositivo y si fue automática se completan al guardar.</summary>
public sealed record AuditDetail
{
    /// <summary>Sobre qué recayó la acción, tal como se lee en la frase: «cambió el rol de <b>Marco Vélez</b>».</summary>
    public string? Object { get; init; }
    public string? Reason { get; init; }
    public string Result { get; init; } = AuditLog.Ok;
    public bool? Sensitive { get; init; }
    public bool? Automatic { get; init; }
    /// <summary>Une los intentos fallidos seguidos de una misma IP.</summary>
    public Guid? GroupId { get; init; }
    public IReadOnlyList<AuditChange> Changes { get; init; } = [];
}

/// <summary>Registro inmutable de una acción. Nunca se edita ni se borra: la base lo impide con un trigger.</summary>
public sealed class AuditLog : Entity
{
    public const string Ok = "Correcto";

    /// <summary>Acciones que se resaltan como sensibles: accesos de soporte, planes, roles, suspensiones y seguridad.</summary>
    public static readonly IReadOnlySet<string> SensitiveActions = new HashSet<string>(StringComparer.Ordinal)
    {
        "admin.bootstrapped", "company.archive_restored", "company.archived", "company.modules_changed", "company.plan_changed", "platform.billing_changed", "platform.grace_changed", "plan.created", "plan.updated",
        "company.reactivated", "company.suspended", "device.new", "login.blocked", "login.failed", "member.deactivated",
        "member.operational_role_changed", "member.permission_exceptions_changed", "member.platform_access_changed",
        "member.platform_password_reset", "member.reactivated", "member.role_changed", "session.refresh_reuse",
        "support.ended", "support.expired", "support.extended", "support.started",
    };

    private AuditLog() { }

    /// <summary>El antes y después de cada campo. Vacío en los registros antiguos, que solo guardaban nombres internos.</summary>
    public IReadOnlyList<AuditChange> ReadChanges()
    {
        if (string.IsNullOrWhiteSpace(Changes)) return [];
        try { return JsonSerializer.Deserialize<List<AuditChange>>(Changes, JsonSerializerOptions.Web) ?? []; }
        catch (JsonException) { return []; }
    }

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
    public string? ObjectName { get; private set; }
    public string? Reason { get; private set; }
    public string Result { get; private set; } = Ok;
    public string? IpAddress { get; private set; }
    public string? Device { get; private set; }
    public bool Sensitive { get; private set; }
    public bool? Automatic { get; private set; }
    public Guid? GroupId { get; private set; }

    public static AuditLog Create(
        AuditScope scope, AuditCategory category, Guid? companyId, DateTimeOffset at, Guid? userId, string userName,
        string action, string description, string? entityType = null, string? entityId = null, string? changes = null,
        AuditDetail? detail = null) => new()
    {
        Scope = scope,
        Category = category,
        CompanyId = companyId,
        OccurredAt = at,
        UserId = userId,
        UserName = Cut(userName, 120)!,
        Action = action,
        Description = Cut(AuditSecrets.Mask(description), 1000)!,
        EntityType = entityType,
        EntityId = entityId,
        Changes = detail is { Changes.Count: > 0 }
            ? JsonSerializer.Serialize(detail.Changes.Select(AuditSecrets.Mask), JsonSerializerOptions.Web)
            : changes,
        ObjectName = Cut(AuditSecrets.Mask(detail?.Object), 200),
        Reason = Cut(AuditSecrets.Mask(detail?.Reason?.Trim()), 500),
        Result = detail?.Result ?? Ok,
        Sensitive = detail?.Sensitive ?? SensitiveActions.Contains(action),
        Automatic = detail?.Automatic,
        GroupId = detail?.GroupId,
    };

    /// <summary>Completa desde dónde se hizo. Lo llama el guardado una sola vez, antes de insertar.</summary>
    public void SetOrigin(string? ipAddress, string? device, bool automatic)
    {
        IpAddress ??= Cut(ipAddress, 64);
        Device ??= Cut(device, 160);
        Automatic ??= automatic;
    }

    private static string? Cut(string? value, int length) => value is { } text && text.Length > length ? text[..length] : value;
}
