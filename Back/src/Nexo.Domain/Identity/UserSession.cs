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
    /// <summary>Última vez que se escribió la contraseña en esta sesión. Las acciones críticas la vuelven a pedir.</summary>
    public DateTimeOffset? PasswordConfirmedAt { get; private set; }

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

    public void ConfirmPassword(DateTimeOffset now) => PasswordConfirmedAt = now;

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

/// <summary>
/// Acceso excepcional del superadministrador a un espacio: exige motivo, siempre es de solo lectura, tiene vencimiento y queda
/// auditado. Cada superadministrador tiene como máximo uno abierto.
/// </summary>
public sealed class SupportAccessGrant : Entity
{
    private SupportAccessGrant() { }

    public Guid CompanyId { get; private set; }
    public Guid PlatformUserId { get; private set; }
    public string Reason { get; private set; } = "";
    public string? Ticket { get; private set; }
    public bool AsOwner { get; private set; }
    /// <summary>Solo es verdadero en accesos antiguos. Los nuevos nunca permiten escribir.</summary>
    public bool AllowWrites { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    /// <summary>Si venció solo, es igual a <see cref="ExpiresAt"/>.</summary>
    public DateTimeOffset? EndedAt { get; private set; }
    public int ExtendedMinutes { get; private set; }
    /// <summary>Consultas a datos de la empresa hechas durante el acceso.</summary>
    public int Reads { get; private set; }

    public static Result<SupportAccessGrant> Start(Guid companyId, Guid platformUserId, string reason, string? ticket,
        TimeSpan duration, DateTimeOffset now, bool asOwner = false)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return Error.Validation("support.reason_required", "El motivo es obligatorio para acceder.");
        if (duration <= TimeSpan.Zero)
            return Error.Validation("support.duration_invalid", "La duración del acceso no es válida.");
        return new SupportAccessGrant
        {
            CompanyId = companyId,
            PlatformUserId = platformUserId,
            Reason = reason.Trim(),
            AsOwner = asOwner,
            Ticket = string.IsNullOrWhiteSpace(ticket) ? null : ticket.Trim(),
            StartedAt = now,
            ExpiresAt = now + duration,
        };
    }

    public bool IsActive(DateTimeOffset now) => EndedAt is null && now < ExpiresAt;

    /// <summary>Suma tiempo a un acceso abierto sin pasar del máximo desde que empezó.</summary>
    public Result Extend(TimeSpan duration, TimeSpan maximum, DateTimeOffset now)
    {
        if (!IsActive(now)) return Error.Conflict("support.ended", "El acceso de soporte ya terminó.");
        if (ExpiresAt + duration > StartedAt + maximum)
            return Error.Conflict("support.maximum", $"Un acceso de soporte dura como máximo {maximum.TotalMinutes:0} minutos. Cierra este y abre otro.");
        ExpiresAt += duration;
        ExtendedMinutes += (int)duration.TotalMinutes;
        return Result.Success();
    }

    public void End(DateTimeOffset now) => EndedAt ??= now;
}
