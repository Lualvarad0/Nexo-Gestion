using Nexo.Domain.Common;

namespace Nexo.Domain.Identity;

/// <summary>
/// Sesión revocable (enfoque de Nudo ampliado). Cada access token lleva el Id de la sesión (<c>sid</c>); el refresh token
/// rota en cada uso y solo se guarda su hash. Presentar un refresh token ya rotado se trata como robo: se revoca la sesión.
/// </summary>
public sealed class UserSession : Entity
{
    private UserSession() { }

    public Guid UserId { get; private set; }
    public Guid? CompanyId { get; private set; }
    public Guid? SupportGrantId { get; private set; }
    public string RefreshTokenHash { get; private set; } = "";
    public string? PreviousRefreshTokenHash { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset LastRefreshedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? RevokedReason { get; private set; }
    public string? UserAgent { get; private set; }
    public string? IpAddress { get; private set; }

    public static UserSession Start(Guid userId, Guid? companyId, string refreshTokenHash, DateTimeOffset now, TimeSpan lifetime,
        string? userAgent, string? ipAddress, Guid? supportGrantId = null) => new()
    {
        UserId = userId,
        CompanyId = companyId,
        SupportGrantId = supportGrantId,
        RefreshTokenHash = refreshTokenHash,
        CreatedAt = now,
        LastRefreshedAt = now,
        ExpiresAt = now + lifetime,
        UserAgent = userAgent is { Length: > 256 } ? userAgent[..256] : userAgent,
        IpAddress = ipAddress,
    };

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && now < ExpiresAt;

    public void Rotate(string newRefreshTokenHash, DateTimeOffset now)
    {
        PreviousRefreshTokenHash = RefreshTokenHash;
        RefreshTokenHash = newRefreshTokenHash;
        LastRefreshedAt = now;
    }

    public void SwitchCompany(Guid companyId) => CompanyId = companyId;

    /// <summary>La sesión de soporte vence junto con el acceso que la originó.</summary>
    public void ExtendUntil(DateTimeOffset expiresAt) => ExpiresAt = expiresAt;

    public void Revoke(DateTimeOffset now, string reason)
    {
        if (RevokedAt is not null) return;
        RevokedAt = now;
        RevokedReason = reason;
    }
}

/// <summary>Acceso excepcional del superadministrador a un espacio: exige motivo, tiene vencimiento y queda auditado.</summary>
public sealed class SupportAccessGrant : Entity
{
    private SupportAccessGrant() { }

    public Guid CompanyId { get; private set; }
    public Guid PlatformUserId { get; private set; }
    public string Reason { get; private set; } = "";
    public string? Ticket { get; private set; }
    public bool AsOwner { get; private set; }
    public bool AllowWrites { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? EndedAt { get; private set; }

    public static readonly TimeSpan[] AllowedDurations = [TimeSpan.FromMinutes(30), TimeSpan.FromHours(1), TimeSpan.FromHours(2)];

    public static readonly TimeSpan MaximumLength = TimeSpan.FromHours(4);

    public static Result<SupportAccessGrant> Start(Guid companyId, Guid platformUserId, string reason, string? ticket,
        TimeSpan duration, DateTimeOffset now, bool asOwner = false, bool allowWrites = false)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return Error.Validation("support.reason_required", "El motivo es obligatorio para acceder.");
        if (!AllowedDurations.Contains(duration))
            return Error.Validation("support.duration_invalid", "La duración debe ser de 30 minutos, 1 hora o 2 horas.");
        return new SupportAccessGrant
        {
            CompanyId = companyId,
            PlatformUserId = platformUserId,
            Reason = reason.Trim(),
            AsOwner = asOwner,
            AllowWrites = allowWrites,
            Ticket = string.IsNullOrWhiteSpace(ticket) ? null : ticket.Trim(),
            StartedAt = now,
            ExpiresAt = now + duration,
        };
    }

    public bool IsActive(DateTimeOffset now) => EndedAt is null && now < ExpiresAt;

    /// <summary>Suma tiempo a un acceso abierto, hasta un máximo de cuatro horas desde que empezó.</summary>
    public Result Extend(TimeSpan duration, DateTimeOffset now)
    {
        if (!IsActive(now)) return Error.Conflict("support.ended", "El acceso de soporte ya terminó.");
        if (!AllowedDurations.Contains(duration))
            return Error.Validation("support.duration_invalid", "La duración debe ser de 30 minutos, 1 hora o 2 horas.");
        if (ExpiresAt + duration > StartedAt + MaximumLength)
            return Error.Conflict("support.maximum", "Un acceso de soporte dura como máximo 4 horas. Cierra este y abre otro.");
        ExpiresAt += duration;
        return Result.Success();
    }

    public void End(DateTimeOffset now) => EndedAt ??= now;
}
