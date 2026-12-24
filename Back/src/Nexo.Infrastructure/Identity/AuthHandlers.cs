using Nexo.Application.Team;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Identity;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;

namespace Nexo.Infrastructure.Identity;

internal static class AuthErrors
{
    public static Error InvalidCredentials => Error.Unauthorized("auth.invalid_credentials", "Correo o contraseña incorrectos.");
    public static Error LockedOut(DateTimeOffset end)
    {
        var minutes = Math.Max(1, (int)Math.Ceiling((end - DateTimeOffset.UtcNow).TotalMinutes));
        return Error.Unauthorized("auth.locked_out",
            $"Demasiados intentos. Intenta de nuevo en {minutes} {(minutes == 1 ? "minuto" : "minutos")}");
    }
    public static Error SessionExpired => Error.Unauthorized("auth.session_expired", "Tu sesión terminó. Ingresa nuevamente.");
    public static Error NoSession => Error.Unauthorized("auth.no_session", "Ingresa para continuar.");
}

internal sealed class LoginHandler(UserManager<AppUser> users, ISystemDbContext db, SessionIssuer sessions, TimeProvider clock)
    : IHandler<LoginCommand, AuthResult>
{
    private static readonly Lazy<string> DummyHash = new(() =>
        new PasswordHasher<AppUser>().HashPassword(null!, Guid.NewGuid().ToString()));

    public async Task<Result<AuthResult>> Handle(LoginCommand c, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(c.Email.Trim());
        if (user is null || user.IsDisabled || user.PasswordHash is null)
        {
            // Mantener el coste de verificación sin identificar cuentas inactivas o ausentes.
            users.PasswordHasher.VerifyHashedPassword(null!, DummyHash.Value, c.Password);
            return await RejectAsync(c, null, AuthErrors.InvalidCredentials, ct);
        }
        var correct = await users.CheckPasswordAsync(user, c.Password);
        if (await users.IsLockedOutAsync(user))
            return await RejectAsync(c, user, correct ? AuthErrors.LockedOut(user.LockoutEnd!.Value) : AuthErrors.InvalidCredentials, ct);
        if (!correct)
        {
            await users.AccessFailedAsync(user);
            await RecordLockoutAsync(user);
            return await RejectAsync(c, user, AuthErrors.InvalidCredentials, ct);
        }

        if (user.TwoFactorEnabled)
        {
            if (string.IsNullOrWhiteSpace(c.TotpCode))
                return Error.Unauthorized("auth.totp_required", "Ingresa el código de verificación de tu aplicación.");
            if (!await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, c.TotpCode.Trim()))
            {
                await users.AccessFailedAsync(user);
                await RecordLockoutAsync(user);
                return await RejectAsync(c, user, Error.Unauthorized("auth.totp_invalid", "El código de verificación no es correcto."), ct);
            }
        }
        await users.ResetAccessFailedCountAsync(user);

        if (user.IsPlatformAdmin)
        {
            await AcceptedAsync(user, null, c.Client, ct);
            return await sessions.StartAsync(user, null, null, c.Client, ct);
        }

        var memberships = await db.Memberships.Where(m => m.UserId == user.Id && m.Status == MembershipStatus.Active)
            .Join(db.Companies, m => m.CompanyId, co => co.Id, (m, co) => new { m.CompanyId, co.Name, co.Status })
            .ToListAsync(ct);
        var active = memberships.Where(m => m.Status == CompanyStatus.Active).OrderBy(m => m.Name).ToList();
        if (active.Count == 0)
        {
            var suspended = memberships.FirstOrDefault(m => m.Status == CompanyStatus.Suspended);
            return await RejectAsync(c, user, suspended is not null
                ? Error.Forbidden("company.suspended",
                    $"El espacio de {suspended.Name} está suspendido. Contacta al administrador de la plataforma.")
                : Error.Forbidden("membership.none", "Tu cuenta no tiene acceso a ningún espacio de trabajo activo."), ct);
        }

        var companyId = active.FirstOrDefault(m => m.CompanyId == c.CompanyId)?.CompanyId
                        ?? active.FirstOrDefault(m => m.CompanyId == user.LastCompanyId)?.CompanyId
                        ?? active[0].CompanyId;
        await AcceptedAsync(user, companyId, c.Client, ct);
        return await sessions.StartAsync(user, companyId, null, c.Client, ct);
    }

    /// <summary>Queda en el contexto y se guarda junto con la sesión nueva.</summary>
    private async Task AcceptedAsync(AppUser user, Guid? companyId, ClientInfo client, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var device = DeviceName.Short(client.UserAgent);
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.Security, companyId, now, user.Id, user.FullName,
            "login.succeeded", $"{user.FullName} inició sesión.", "User", user.Id.ToString(), detail: new AuditDetail { Object = user.Email }));
        // Solo se avisa si ya había entrado antes desde otro lugar: el primer ingreso de una cuenta no es un dispositivo nuevo.
        if (string.IsNullOrWhiteSpace(client.UserAgent)) return;
        var known = await db.Sessions.Where(s => s.UserId == user.Id && s.UserAgent != null && s.UserAgent != "").Select(s => s.UserAgent).Distinct().ToListAsync(ct);
        if (known.Count > 0 && known.All(agent => DeviceName.Short(agent) != device))
            db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.Security, companyId, now, user.Id, user.FullName,
                "device.new", $"{user.FullName} entró desde un dispositivo nuevo: {device}.", "User", user.Id.ToString(),
                detail: new AuditDetail { Object = device, Changes = [new("Dispositivo", DeviceName.Short(known[^1]), device)] }));
    }

    /// <summary>Deja constancia cuando el último fallo bloqueó la cuenta. Se guarda junto con ese intento.</summary>
    private async Task RecordLockoutAsync(AppUser user)
    {
        if (!await users.IsLockedOutAsync(user)) return;
        var now = clock.GetUtcNow();
        var minutes = Math.Max(1, (int)Math.Round((user.LockoutEnd!.Value - now).TotalMinutes));
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.Security, null, now, null, "Sistema", "login.blocked",
            $"Bloqueó la cuenta {user.Email} por {minutes} minutos tras varios intentos fallidos.", "User", user.Id.ToString(),
            detail: new AuditDetail { Object = user.Email, Result = $"Bloqueada {minutes} min", Automatic = true, Reason = "Demasiados intentos fallidos seguidos" }));
    }

    private async Task<Error> RejectAsync(LoginCommand c, AppUser? user, Error error, CancellationToken ct)
    {
        var email = LoginAudit.Email(c.Email);
        var now = clock.GetUtcNow();
        // Los fallos seguidos de una misma IP comparten grupo y se muestran como una sola línea con el número de intentos.
        Guid? group = null;
        if (c.Client.IpAddress is { } ip)
        {
            var since = now - LoginAudit.GroupWindow;
            var last = await db.AuditLogs.AsNoTracking()
                .Where(a => a.IpAddress == ip && a.OccurredAt >= since && (a.Action == "login.failed" || a.Action == "login.succeeded"))
                .OrderByDescending(a => a.OccurredAt).Select(a => new { a.Action, a.GroupId }).FirstOrDefaultAsync(ct);
            group = last?.Action == "login.failed" ? last.GroupId : null;
        }
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.Security, null, now, user?.Id, user?.FullName ?? "Desconocido",
            "login.failed", $"Intento fallido de inicio de sesión para {email}.", "User", user?.Id.ToString(),
            detail: new AuditDetail { Object = email, Result = "Rechazado", Reason = LoginAudit.Reason(error, user is not null), GroupId = group ?? Guid.CreateVersion7() }));
        await db.SaveChangesAsync(ct);
        return error;
    }
}

internal static class LoginAudit
{
    public static readonly TimeSpan GroupWindow = TimeSpan.FromMinutes(15);

    /// <summary>La persona que entra ve un mensaje neutro; en la auditoría sí se dice qué falló.</summary>
    public static string Reason(Error error, bool knownAccount) => error.Code switch
    {
        "auth.invalid_credentials" => knownAccount ? "Contraseña incorrecta" : "No hay una cuenta activa con ese correo",
        "auth.locked_out" => "La cuenta está bloqueada por intentos fallidos",
        "auth.totp_invalid" => "Código de verificación incorrecto",
        "company.suspended" => "Su empresa está suspendida",
        "membership.none" => "No tiene acceso a ninguna empresa activa",
        _ => "No se pudo iniciar sesión",
    };

    /// <summary>Solo se guarda si tiene forma de correo: por error se puede escribir la contraseña en ese campo.</summary>
    public static string Email(string typed)
    {
        var value = typed.Trim().ToLowerInvariant();
        return value.Length <= 120 && System.Text.RegularExpressions.Regex.IsMatch(value, @"^[^@\s]+@[a-z0-9-]+(\.[a-z0-9-]+)+$") ? value : "un correo no válido";
    }
}

internal sealed class RefreshHandler(
    ISystemDbContext db, UserManager<AppUser> users, ISecureTokens tokens, SessionIssuer sessions, TimeProvider clock)
    : IHandler<RefreshCommand, AuthResult>
{
    /// <summary>Margen para reintentos concurrentes (varias pestañas): se entrega un access token sin volver a rotar.</summary>
    private static readonly TimeSpan RotationGrace = TimeSpan.FromSeconds(30);

    public async Task<Result<AuthResult>> Handle(RefreshCommand c, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(c.RefreshToken)) return AuthErrors.NoSession;
        var now = clock.GetUtcNow();
        var hash = tokens.Hash(c.RefreshToken);

        var session = await db.Sessions.FirstOrDefaultAsync(s => s.RefreshTokenHash == hash, ct);
        if (session is null)
        {
            var rotated = await db.Sessions.FirstOrDefaultAsync(s => s.PreviousRefreshTokenHash == hash, ct);
            if (rotated is null) return AuthErrors.SessionExpired;
            if (rotated.IsActive(now) && now - rotated.LastRefreshedAt <= RotationGrace)
                return await ContinueAsync(rotated, null, ct);

            // Un refresh token ya rotado reapareció fuera del margen: posible robo. Se revoca la sesión completa.
            rotated.Revoke(now, "refresh_token_reuse");
            db.AuditLogs.Add(AuditLog.Create(AuditScope.Company, AuditCategory.Security, rotated.CompanyId, now, rotated.UserId, "Sistema",
                "session.refresh_reuse", "Se detectó una credencial de sesión ya usada y se cerró la sesión.", "UserSession",
                rotated.Id.ToString(), detail: new AuditDetail { Result = "Sesión cerrada", Automatic = true, Reason = "Posible copia de la sesión" }));
            await db.SaveChangesAsync(ct);
            return AuthErrors.SessionExpired;
        }

        if (!session.IsActive(now)) return AuthErrors.SessionExpired;
        if (await sessions.CheckWorkspaceAsync(session, ct) is { } error)
        {
            session.Revoke(now, "workspace_unavailable");
            await db.SaveChangesAsync(ct);
            return error;
        }

        var (refresh, newHash) = tokens.Generate();
        session.Rotate(newHash, now);
        await db.SaveChangesAsync(ct);
        return await ContinueAsync(session, refresh, ct);
    }

    private async Task<Result<AuthResult>> ContinueAsync(UserSession session, string? refresh, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(session.UserId.ToString());
        if (user is null) return AuthErrors.SessionExpired;
        return await sessions.ContinueAsync(user, session, refresh, ct);
    }
}

internal sealed class LogoutHandler(ISystemDbContext db, ICurrentUser current, ISecureTokens tokens, TimeProvider clock)
    : IHandler<LogoutCommand, Done>
{
    public async Task<Result<Done>> Handle(LogoutCommand c, CancellationToken ct)
    {
        UserSession? session = null;
        if (current.SessionId is { } sid) session = await db.Sessions.FirstOrDefaultAsync(s => s.Id == sid, ct);
        if (session is null && !string.IsNullOrWhiteSpace(c.RefreshToken))
        {
            var hash = tokens.Hash(c.RefreshToken);
            session = await db.Sessions.FirstOrDefaultAsync(s => s.RefreshTokenHash == hash, ct);
        }
        if (session is not null)
        {
            var now = clock.GetUtcNow();
            session.Revoke(now, "logout");
            // Cerrar sesión dentro de una empresa también termina el acceso de soporte.
            if (session.SupportGrantId is { } grantId && await db.SupportGrants.FirstOrDefaultAsync(g => g.Id == grantId, ct) is { } grant && grant.IsActive(now))
                await SupportAudit.EndAsync(db, grant, current.UserId ?? session.UserId, current.Name, now, "Cerró su sesión", ct);
            await db.SaveChangesAsync(ct);
        }
        return new Done();
    }
}

internal sealed class SwitchCompanyHandler(ISystemDbContext db, ICurrentUser current, UserManager<AppUser> users, SessionIssuer sessions,
    TimeProvider clock) : IHandler<SwitchCompanyCommand, AuthResult>
{
    public async Task<Result<AuthResult>> Handle(SwitchCompanyCommand c, CancellationToken ct)
    {
        if (current.SessionId is not { } sid) return AuthErrors.NoSession;
        var session = await db.Sessions.FirstOrDefaultAsync(s => s.Id == sid, ct);
        if (session is null || !session.IsActive(clock.GetUtcNow())) return AuthErrors.SessionExpired;
        if (session.SupportGrantId is not null)
            return Error.Forbidden("support.switch_forbidden", "Finaliza el acceso de soporte para cambiar de espacio.");

        var membership = await db.Memberships.FirstOrDefaultAsync(m => m.CompanyId == c.CompanyId && m.UserId == session.UserId &&
                                                                       m.Status == MembershipStatus.Active, ct);
        if (membership is null) return Error.Forbidden("membership.none", "No perteneces a ese espacio de trabajo.");
        var company = await db.Companies.FirstAsync(x => x.Id == c.CompanyId, ct);
        if (company.Status != CompanyStatus.Active)
            return Error.Forbidden("company.suspended", $"El espacio de {company.Name} no está activo.");

        var now = clock.GetUtcNow();
        session.SwitchCompany(company.Id);
        membership.RegisterAccess(now);
        var user = await users.FindByIdAsync(session.UserId.ToString());
        if (user is null) return AuthErrors.SessionExpired;
        user.LastCompanyId = company.Id;
        await db.SaveChangesAsync(ct);
        return await sessions.ContinueAsync(user, session, null, ct);
    }
}

internal sealed class GetSessionHandler(ISystemDbContext db, ICurrentUser current, UserManager<AppUser> users, SessionIssuer sessions)
    : IHandler<GetSessionQuery, SessionDto>
{
    public async Task<Result<SessionDto>> Handle(GetSessionQuery q, CancellationToken ct)
    {
        if (current.SessionId is not { } sid) return AuthErrors.NoSession;
        var session = await db.Sessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sid, ct);
        var user = session is null ? null : await users.FindByIdAsync(session.UserId.ToString());
        if (session is null || user is null) return AuthErrors.SessionExpired;
        return await sessions.DescribeAsync(user, session, ct);
    }
}

internal sealed class InvitationPreviewHandler(ISystemDbContext db, ISecureTokens tokens, UserManager<AppUser> users, TimeProvider clock)
    : IHandler<InvitationPreviewQuery, InvitationPreview>
{
    public async Task<Result<InvitationPreview>> Handle(InvitationPreviewQuery q, CancellationToken ct)
    {
        var invitation = await InvitationLookup.FindAsync(db, tokens, q.Token, ct);
        if (invitation is null) return InvitationLookup.Invalid;
        if (InvitationLookup.StateError(invitation, clock.GetUtcNow()) is { } error) return error;
        var company = await db.Companies.FirstAsync(c => c.Id == invitation.CompanyId, ct);
        var exists = await users.FindByEmailAsync(invitation.Email) is not null;
        return new InvitationPreview(company.Name, invitation.Email, invitation.FullName, RoleNames.Spanish(invitation.Role), exists,
            company.LogoInitials, company.LogoBackground, invitation.ExpiresAt, invitation.Message);
    }
}

internal static class InvitationLookup
{
    public static Error Invalid => Error.NotFound("invitation.invalid", "El enlace de invitación no es válido.");

    public static Task<Invitation?> FindAsync(ISystemDbContext db, ISecureTokens tokens, string token, CancellationToken ct)
    {
        var hash = tokens.Hash(token.Trim());
        return db.Invitations.FirstOrDefaultAsync(i => i.TokenHash == hash, ct);
    }

    public static Error? StateError(Invitation invitation, DateTimeOffset now) => invitation.EffectiveStatus(now) switch
    {
        InvitationStatus.Accepted => Error.Conflict("invitation.already_accepted", "Esta invitación ya fue aceptada. Ingresa con tu correo."),
        InvitationStatus.Revoked => Error.Conflict("invitation.revoked", "Esta invitación fue revocada. Pide una nueva al administrador."),
        InvitationStatus.Expired => Error.Conflict("invitation.expired", "Esta invitación venció. Pide una nueva al administrador."),
        _ => null,
    };
}

internal sealed class AcceptInvitationHandler(
    ISystemDbContext db, ISecureTokens tokens, UserManager<AppUser> users, SessionIssuer sessions, TimeProvider clock, IInvitationQuotaLock quotaLock)
    : IHandler<AcceptInvitationCommand, AuthResult>
{
    public async Task<Result<AuthResult>> Handle(AcceptInvitationCommand c, CancellationToken ct)
    {
        var hash = tokens.Hash(c.Token.Trim());
        var companyId = await db.Invitations.Where(i => i.TokenHash == hash).Select(i => (Guid?)i.CompanyId).FirstOrDefaultAsync(ct);
        if (companyId is null) return InvitationLookup.Invalid;
        await using var quotaTx = await quotaLock.AcquireAsync(db, companyId.Value, ct);
        var now = clock.GetUtcNow();
        var invitation = await InvitationLookup.FindAsync(db, tokens, c.Token, ct);
        if (invitation is null) return InvitationLookup.Invalid;
        if (InvitationLookup.StateError(invitation, now) is { } stateError) return stateError;

        var user = await users.FindByEmailAsync(invitation.Email);
        if (user is null)
        {
            user = AppUser.Create(invitation.Email, c.FullName, now);
            var created = await users.CreateAsync(user, c.Password);
            if (!created.Succeeded)
                return new Error("auth.password_invalid", "La contraseña no cumple los requisitos.")
                {
                    Details = new Dictionary<string, string[]> { ["password"] = [.. created.Errors.Select(e => e.Description)] },
                };
        }
        else if (!await users.CheckPasswordAsync(user, c.Password))
        {
            return Error.Unauthorized("auth.existing_account", "Ya tienes una cuenta con este correo. Usa tu contraseña actual.");
        }
        if (user.IsPlatformAdmin)
            return Error.Forbidden("invitation.platform_admin", "Una cuenta de la plataforma no puede unirse a un espacio de empresa.");

        var accepted = invitation.Accept(user.Id, now);
        if (accepted.IsFailure) return accepted.Error!;

        var membership = await db.Memberships.IgnoreQueryFilters()
            .FirstOrDefaultAsync(m => m.CompanyId == invitation.CompanyId && m.UserId == user.Id, ct);
        if (membership is null)
        {
            db.Memberships.Add(CompanyMembership.Create(invitation.CompanyId, user.Id, invitation.Role, invitation.BranchIds));
        }
        else
        {
            membership.ChangeRole(invitation.Role);
            membership.Reactivate();
        }

        var company = await db.Companies.FirstAsync(x => x.Id == invitation.CompanyId, ct);
        if (invitation.Kind == InvitationKind.Owner && company.Status == CompanyStatus.Pending) company.Activate();
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Company, AuditCategory.Security, company.Id, now, user.Id, user.FullName,
            "invitation.accepted", $"{user.FullName} aceptó la invitación como {RoleNames.Spanish(invitation.Role)}.", "Invitation",
            invitation.Id.ToString(), detail: new AuditDetail { Object = company.Name, Changes = [new("Rol", null, RoleNames.Spanish(invitation.Role))] }));
        await db.SaveChangesAsync(ct);
        await quotaTx.CommitAsync(ct);

        if (company.Status != CompanyStatus.Active)
            return Error.Forbidden("company.suspended", $"El espacio de {company.Name} no está activo.");
        return await sessions.StartAsync(user, company.Id, null, c.Client, ct);
    }
}

internal sealed class StartSupportAccessHandler(
    ISystemDbContext db, ICurrentUser current, UserManager<AppUser> users, SessionIssuer sessions, IEmailSender email, TimeProvider clock)
    : IHandler<StartSupportAccessCommand, AuthResult>
{
    public async Task<Result<AuthResult>> Handle(StartSupportAccessCommand c, CancellationToken ct)
    {
        var user = current.UserId is { } id ? await users.FindByIdAsync(id.ToString()) : null;
        if (user is null || !user.IsPlatformAdmin || current.IsSupportSession)
            return Error.Forbidden("platform.forbidden", "Solo la administración de la plataforma puede solicitar acceso de soporte.");
        var company = await db.Companies.FirstOrDefaultAsync(x => x.Id == c.CompanyId, ct);
        if (company is null) return Error.NotFound("company.not_found", "No encontramos la empresa.");
        if (company.Status == CompanyStatus.Archived) return Error.Conflict("company.archived", "Primero restaura la empresa.");
        if (company.Status == CompanyStatus.Pending)
            return Error.Conflict("company.pending", "El espacio aún no tiene datos: está pendiente de activación.");

        var ownerId = await db.Memberships.Where(m => m.CompanyId == company.Id && m.Role == CompanyRole.CompanyOwner &&
            m.Status == MembershipStatus.Active).OrderBy(m => m.CreatedAt).Select(m => (Guid?)m.UserId).FirstOrDefaultAsync(ct);
        var owner = ownerId is { } ownerUserId ? await users.FindByIdAsync(ownerUserId.ToString()) : null;
        if (c.AsOwner && (company.Status != CompanyStatus.Active || owner is null))
            return Error.Conflict("support.owner_unavailable", "La empresa debe tener un propietario activo para usar este acceso.");

        var now = clock.GetUtcNow();
        var started = SupportAccessGrant.Start(company.Id, user.Id, c.Reason, c.Ticket, TimeSpan.FromMinutes(c.DurationMinutes),
            now, c.AsOwner, !c.ReadOnly);
        if (started.IsFailure) return started.Error!;
        var grant = started.Value;
        db.SupportGrants.Add(grant);

        var duration = c.DurationMinutes == 30 ? "30 min" : c.DurationMinutes == 60 ? "1 hora" : "2 horas";
        var mode = grant.AsOwner ? "Propietario" : "Soporte";
        var permission = grant.AllowWrites ? "con edición" : "solo lectura";
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.SupportAccess, company.Id, now, user.Id, user.FullName,
            "support.started", $"Acceso como {mode} a {company.Slug} ({duration}, {permission}) · Motivo: {grant.Reason}" +
                               (grant.Ticket is null ? "" : $", ticket {grant.Ticket}"), "SupportAccessGrant", grant.Id.ToString(),
            detail: new AuditDetail
            {
                Object = company.Name, Reason = grant.Reason + (grant.Ticket is null ? "" : $" · Ticket {grant.Ticket}"), Result = "Abierto",
                Changes = [new("Duración", null, duration), new("Acceso", null, $"{mode}, {permission}"), new("Vence", null, SupportAudit.Hour(grant.ExpiresAt))],
            }));
        if (current.SessionId is { } sid && await db.Sessions.FirstOrDefaultAsync(s => s.Id == sid, ct) is { } platformSession)
            platformSession.Revoke(now, "support_started");
        await db.SaveChangesAsync(ct);

        await email.SendAsync(new EmailMessage(owner?.Email ?? company.ContactEmail, $"Acceso de soporte a {company.Name}",
            "Soporte de Nexo Gestión ingresó a tu espacio",
            [$"{user.FullName}, de la administración de Nexo Gestión, inició un acceso como {mode} ({permission}) a {company.Name}.",
             "El acceso vence automáticamente y queda registrado en el historial."])
        {
            Preheader = $"Motivo: {grant.Reason}",
            Greeting = $"Hola, {owner?.FullName ?? company.ContactName}:",
            Details = [new EmailDetail("Motivo", grant.Reason), new EmailDetail("Duración", duration),
                new EmailDetail("Ticket", grant.Ticket ?? "—")],
            Footnote = "Si no solicitaste soporte, responde a este correo.",
        }, ct);
        return await sessions.StartAsync(user, company.Id, grant, c.Client, ct);
    }
}

internal sealed class EndSupportAccessHandler(
    ISystemDbContext db, ICurrentUser current, UserManager<AppUser> users, SessionIssuer sessions, TimeProvider clock)
    : IHandler<EndSupportAccessCommand, AuthResult>
{
    public async Task<Result<AuthResult>> Handle(EndSupportAccessCommand c, CancellationToken ct)
    {
        if (current.SessionId is not { } sid) return AuthErrors.NoSession;
        var session = await db.Sessions.FirstOrDefaultAsync(s => s.Id == sid, ct);
        if (session?.SupportGrantId is not { } grantId) return Error.Conflict("support.none", "No hay un acceso de soporte activo.");
        var user = await users.FindByIdAsync(session.UserId.ToString());
        if (user is null) return AuthErrors.SessionExpired;

        var now = clock.GetUtcNow();
        var grant = await db.SupportGrants.FirstAsync(g => g.Id == grantId, ct);
        session.Revoke(now, "support_ended");
        await SupportAudit.EndAsync(db, grant, user.Id, user.FullName, now, null, ct);
        await db.SaveChangesAsync(ct);
        return await sessions.StartAsync(user, null, null, c.Client, ct);
    }
}

internal static class SupportAudit
{
    public static string Hour(DateTimeOffset at) => at.ToOffset(TimeSpan.FromHours(-5)).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    public static string Length(TimeSpan time)
    {
        var minutes = Math.Max(1, (int)Math.Round(time.TotalMinutes));
        return minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";
    }

    public static async Task EndAsync(ISystemDbContext db, SupportAccessGrant grant, Guid userId, string userName, DateTimeOffset now, string? note, CancellationToken ct)
    {
        grant.End(now);
        var company = await db.Companies.Where(x => x.Id == grant.CompanyId).Select(x => new { x.Slug, x.Name }).FirstAsync(ct);
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.SupportAccess, grant.CompanyId, now, userId, userName,
            "support.ended", $"Finalizó acceso como {(grant.AsOwner ? "Propietario" : "Soporte")} a {company.Slug}", "SupportAccessGrant", grant.Id.ToString(),
            detail: new AuditDetail
            {
                Object = company.Name, Reason = grant.Reason, Result = "Cerrado",
                Changes = [new("Duración", null, Length(now - grant.StartedAt)), .. note is null ? Array.Empty<AuditChange>() : [new AuditChange("Cierre", null, note)]],
            }));
    }
}

internal sealed class ExtendSupportAccessHandler(
    ISystemDbContext db, ICurrentUser current, UserManager<AppUser> users, SessionIssuer sessions, ISecureTokens tokens, TimeProvider clock)
    : IHandler<ExtendSupportAccessCommand, AuthResult>
{
    public async Task<Result<AuthResult>> Handle(ExtendSupportAccessCommand c, CancellationToken ct)
    {
        if (current.SessionId is not { } sid) return AuthErrors.NoSession;
        var session = await db.Sessions.FirstOrDefaultAsync(s => s.Id == sid, ct);
        if (session?.SupportGrantId is not { } grantId) return Error.Conflict("support.none", "No hay un acceso de soporte activo.");
        var user = await users.FindByIdAsync(session.UserId.ToString());
        if (user is null) return AuthErrors.SessionExpired;

        var now = clock.GetUtcNow();
        var grant = await db.SupportGrants.FirstAsync(g => g.Id == grantId, ct);
        var before = grant.ExpiresAt;
        var extended = grant.Extend(TimeSpan.FromMinutes(c.DurationMinutes), now);
        if (extended.IsFailure) return extended.Error!;
        session.ExtendUntil(grant.ExpiresAt);
        // Se entrega un refresh token nuevo para que la cookie dure lo mismo que el acceso.
        var (refresh, hash) = tokens.Generate();
        session.Rotate(hash, now);
        var company = await db.Companies.Where(x => x.Id == grant.CompanyId).Select(x => new { x.Slug, x.Name }).FirstAsync(ct);
        var length = SupportAudit.Length(TimeSpan.FromMinutes(c.DurationMinutes));
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.SupportAccess, grant.CompanyId, now, user.Id, user.FullName,
            "support.extended", $"Amplió {length} el acceso a {company.Slug} · Motivo: {c.Reason.Trim()}", "SupportAccessGrant", grant.Id.ToString(),
            detail: new AuditDetail
            {
                Object = company.Name, Reason = c.Reason, Result = $"Ampliado {length}",
                Changes = [new("Vence", SupportAudit.Hour(before), SupportAudit.Hour(grant.ExpiresAt))],
            }));
        await db.SaveChangesAsync(ct);
        return await sessions.ContinueAsync(user, session, refresh, ct);
    }
}

internal sealed class TwoFactorSetupHandler(ICurrentUser current, UserManager<AppUser> users) : IHandler<TwoFactorSetupQuery, TwoFactorSetup>
{
    public async Task<Result<TwoFactorSetup>> Handle(TwoFactorSetupQuery q, CancellationToken ct)
    {
        var user = current.UserId is { } id ? await users.FindByIdAsync(id.ToString()) : null;
        if (user is null) return AuthErrors.NoSession;
        var key = await users.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await users.ResetAuthenticatorKeyAsync(user);
            key = await users.GetAuthenticatorKeyAsync(user);
        }
        var issuer = UrlEncoder.Default.Encode("Nexo Gestión");
        var uri = $"otpauth://totp/{issuer}:{UrlEncoder.Default.Encode(user.Email!)}?secret={key}&issuer={issuer}&digits=6";
        return new TwoFactorSetup(key!, uri);
    }
}

internal sealed class EnableTwoFactorHandler(ICurrentUser current, UserManager<AppUser> users) : IHandler<EnableTwoFactorCommand, Done>
{
    public async Task<Result<Done>> Handle(EnableTwoFactorCommand c, CancellationToken ct)
    {
        var user = current.UserId is { } id ? await users.FindByIdAsync(id.ToString()) : null;
        if (user is null) return AuthErrors.NoSession;
        if (!await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, c.Code))
            return Error.Validation("auth.totp_invalid", "El código de verificación no es correcto.");
        await users.SetTwoFactorEnabledAsync(user, true);
        return new Done();
    }
}
