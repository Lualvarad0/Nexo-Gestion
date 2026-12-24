using Nexo.Domain.Common;

namespace Nexo.Domain.Identity;

public enum InvitationStatus { Pending, Accepted, Expired, Revoked }

public enum InvitationKind
{
    /// <summary>Invitación inicial al propietario de un espacio, enviada por el superadministrador.</summary>
    Owner,
    /// <summary>Invitación de un colaborador, enviada desde «Equipo y permisos».</summary>
    Member,
}

public enum InvitationReminder { NotActivated, ExpiresSoon }

/// <summary>
/// Invitación con token de un solo uso. Solo se guarda el hash SHA-256 del token: el enlace original no se puede
/// reconstruir desde la base de datos.
/// </summary>
public sealed class Invitation : TenantEntity
{
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromDays(7);

    private Invitation() { }

    public InvitationKind Kind { get; private set; }
    public string Email { get; private set; } = "";
    public string FullName { get; private set; } = "";
    public CompanyRole Role { get; private set; }
    public List<Guid> BranchIds { get; private set; } = [];
    public string TokenHash { get; private set; } = "";
    public DateTimeOffset SentAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public InvitationStatus Status { get; private set; } = InvitationStatus.Pending;
    public Guid? InvitedByUserId { get; private set; }
    public DateTimeOffset? AcceptedAt { get; private set; }
    public Guid? AcceptedUserId { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? Message { get; private set; }
    public DateTimeOffset? OpenedAt { get; private set; }
    public DateTimeOffset? LinkRequestedAt { get; private set; }

    /// <summary>Enlaces de los recordatorios: abren esta misma invitación.</summary>
    public List<string> ReminderHashes { get; private set; } = [];
    public DateTimeOffset? RemindedAt { get; private set; }
    public DateTimeOffset? ExpiryRemindedAt { get; private set; }

    public static Invitation Create(Guid companyId, InvitationKind kind, string email, string fullName, CompanyRole role,
        IEnumerable<Guid> branchIds, string tokenHash, DateTimeOffset now, Guid? invitedBy, string? message = null,
        TimeSpan? lifetime = null)
    {
        var invitation = new Invitation
        {
            Kind = kind,
            Email = email.Trim().ToLowerInvariant(),
            FullName = fullName.Trim(),
            Role = role,
            BranchIds = [.. branchIds.Distinct()],
            TokenHash = tokenHash,
            SentAt = now,
            ExpiresAt = now + (lifetime ?? DefaultLifetime),
            InvitedByUserId = invitedBy,
            Message = string.IsNullOrWhiteSpace(message) ? null : message.Trim(),
        };
        invitation.AssignCompany(companyId);
        return invitation;
    }

    /// <summary>Estado efectivo: una invitación pendiente cuyo plazo pasó se considera vencida aunque el job no haya corrido.</summary>
    public InvitationStatus EffectiveStatus(DateTimeOffset now) =>
        Status == InvitationStatus.Pending && now >= ExpiresAt ? InvitationStatus.Expired : Status;

    public Result Accept(Guid userId, DateTimeOffset now)
    {
        switch (EffectiveStatus(now))
        {
            case InvitationStatus.Accepted:
                return Error.Conflict("invitation.already_accepted", "Esta invitación ya fue aceptada.");
            case InvitationStatus.Revoked:
                return Error.Conflict("invitation.revoked", "Esta invitación fue revocada. Pide una nueva al administrador.");
            case InvitationStatus.Expired:
                Status = InvitationStatus.Expired;
                return Error.Conflict("invitation.expired", "Esta invitación venció. Pide una nueva al administrador.");
        }
        Status = InvitationStatus.Accepted;
        AcceptedAt = now;
        AcceptedUserId = userId;
        return Result.Success();
    }

    public Result Revoke(DateTimeOffset now)
    {
        if (Status is InvitationStatus.Accepted)
            return Error.Conflict("invitation.already_accepted", "No se puede revocar una invitación aceptada.");
        if (Status is InvitationStatus.Revoked)
            return Error.Conflict("invitation.revoked", "La invitación ya estaba revocada.");
        Status = InvitationStatus.Revoked;
        RevokedAt = now;
        return Result.Success();
    }

    /// <summary>Primera vez que se abre el enlace. Devuelve true solo esa vez.</summary>
    public bool MarkOpened(DateTimeOffset now)
    {
        if (OpenedAt is not null) return false;
        OpenedAt = now;
        return true;
    }

    /// <summary>La persona pidió un enlace nuevo. Devuelve false si ya lo pidió en las últimas 24 horas, para no repetir avisos.</summary>
    public bool RequestLink(DateTimeOffset now)
    {
        if (LinkRequestedAt is { } last && now - last < TimeSpan.FromHours(24)) return false;
        LinkRequestedAt = now;
        return true;
    }

    /// <summary>Recordatorio que toca enviar ahora, si toca alguno de los activados en la plantilla.</summary>
    public InvitationReminder? DueReminder(DateTimeOffset now, bool afterThreeDays = true, bool beforeExpiry = true)
    {
        if (EffectiveStatus(now) != InvitationStatus.Pending) return null;
        if (ExpiresAt - now <= TimeSpan.FromDays(1)) return beforeExpiry && ExpiryRemindedAt is null ? InvitationReminder.ExpiresSoon : null;
        return afterThreeDays && RemindedAt is null && now - SentAt >= TimeSpan.FromDays(3) ? InvitationReminder.NotActivated : null;
    }

    // Se guardan pocos: si el correo falla y se reintenta, los más viejos nunca llegaron a nadie.
    public void AddReminderLink(string hash) => ReminderHashes = [.. ReminderHashes.TakeLast(4), hash];

    public void MarkReminded(InvitationReminder reminder, DateTimeOffset now)
    {
        if (reminder == InvitationReminder.ExpiresSoon) ExpiryRemindedAt = now;
        else RemindedAt = now;
    }

    /// <summary>Marca como vencida una invitación pendiente fuera de plazo. Devuelve true si cambió.</summary>
    public bool ExpireIfDue(DateTimeOffset now)
    {
        if (Status != InvitationStatus.Pending || now < ExpiresAt) return false;
        Status = InvitationStatus.Expired;
        return true;
    }
}
