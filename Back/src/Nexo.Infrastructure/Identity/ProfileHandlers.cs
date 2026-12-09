using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Identity;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;

namespace Nexo.Infrastructure.Identity;

internal static class ProfileShared
{
    public static Error NoSession => Error.Unauthorized("auth.no_session", "Tu sesión ya no está vigente.");

    /// <summary>Nombre corto del navegador y del sistema a partir del User-Agent, por ejemplo «Chrome en Windows».</summary>
    public static string Device(string? agent)
    {
        if (string.IsNullOrWhiteSpace(agent)) return "Dispositivo desconocido";
        var browser = agent.Contains("Edg/") ? "Edge"
            : agent.Contains("OPR/") ? "Opera"
            : agent.Contains("Firefox/") ? "Firefox"
            : agent.Contains("Chrome/") ? "Chrome"
            : agent.Contains("Safari/") ? "Safari"
            : "Navegador";
        var os = agent.Contains("Android") ? "Android"
            : agent.Contains("iPhone") || agent.Contains("iPad") ? "iOS"
            : agent.Contains("Windows") ? "Windows"
            : agent.Contains("Mac OS") ? "macOS"
            : agent.Contains("Linux") ? "Linux"
            : "otro sistema";
        return $"{browser} en {os}";
    }

    public static async Task<ProfileDto> BuildAsync(ISystemDbContext db, UserManager<AppUser> users, AppUser user, ICurrentUser current,
        ITenantContext tenant, TimeProvider clock, CancellationToken ct)
    {
        var memberships = await db.Memberships.Where(m => m.UserId == user.Id && m.Status == MembershipStatus.Active).ToListAsync(ct);
        var companyIds = memberships.Select(m => m.CompanyId).ToList();
        var companies = await db.Companies.Where(c => companyIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var branchIds = memberships.SelectMany(m => m.BranchIds).ToList();
        var branches = await db.Branches.Where(b => branchIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var now = clock.GetUtcNow();
        var sessions = await db.Sessions.Where(s => s.UserId == user.Id && s.RevokedAt == null && s.ExpiresAt > now)
            .OrderByDescending(s => s.LastRefreshedAt).ToListAsync(ct);
        var title = memberships.SingleOrDefault(m => m.CompanyId == tenant.CompanyId)?.JobTitle ?? user.JobTitle;
        return new ProfileDto(user.Id, user.FullName, user.Email ?? "", user.Initials, user.IdNumber, user.PhoneNumber, title, user.City,
            user.EmailNotifications, await users.GetTwoFactorEnabledAsync(user), user.IsPlatformAdmin, user.CreatedAt, user.LastLoginAt,
            [.. memberships.OrderBy(m => companies.GetValueOrDefault(m.CompanyId)).Select(m => new ProfileMembership(m.CompanyId,
                companies.GetValueOrDefault(m.CompanyId, "Empresa"), RoleNames.Spanish(m.Role),
                [.. m.BranchIds.Select(b => branches.GetValueOrDefault(b, "Sucursal"))], m.CompanyId == tenant.CompanyId))],
            [.. sessions.Select(s => new ProfileSession(s.Id, Device(s.UserAgent), s.IpAddress, s.CreatedAt, s.LastRefreshedAt, s.Id == current.SessionId))],
            user.BirthDate, user.ProfilePhoto, user.ProfileSignature, user.WhatsAppVerifiedAt.HasValue);
    }
}

internal sealed class GetProfileHandler(ISystemDbContext db, UserManager<AppUser> users, ICurrentUser current, ITenantContext tenant, TimeProvider clock)
    : IHandler<GetProfileQuery, ProfileDto>
{
    public async Task<Result<ProfileDto>> Handle(GetProfileQuery q, CancellationToken ct)
    {
        var user = current.UserId is { } id ? await users.FindByIdAsync(id.ToString()) : null;
        if (user is null) return ProfileShared.NoSession;
        return await ProfileShared.BuildAsync(db, users, user, current, tenant, clock, ct);
    }
}

internal sealed class UpdateProfileHandler(ISystemDbContext db, UserManager<AppUser> users, ICurrentUser current, ITenantContext tenant, TimeProvider clock)
    : IHandler<UpdateProfileCommand, ProfileDto>
{
    public async Task<Result<ProfileDto>> Handle(UpdateProfileCommand c, CancellationToken ct)
    {
        var user = current.UserId is { } id ? await users.FindByIdAsync(id.ToString()) : null;
        if (user is null) return ProfileShared.NoSession;
        user.FullName = c.FullName.Trim();
        user.City = Clean(c.City);
        user.EmailNotifications = c.EmailNotifications;
        user.BirthDate = c.BirthDate;
        var saved = await users.UpdateAsync(user);
        if (!saved.Succeeded) return Error.Validation("profile.invalid", string.Join(" ", saved.Errors.Select(e => e.Description)));
        return await ProfileShared.BuildAsync(db, users, user, current, tenant, clock, ct);
    }

    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}

/// <summary>Cambia la contraseña comprobando la actual y cierra las demás sesiones abiertas.</summary>
internal sealed class ChangePasswordHandler(ISystemDbContext db, UserManager<AppUser> users, ICurrentUser current, TimeProvider clock)
    : IHandler<ChangePasswordCommand, Done>
{
    public async Task<Result<Done>> Handle(ChangePasswordCommand c, CancellationToken ct)
    {
        var user = current.UserId is { } id ? await users.FindByIdAsync(id.ToString()) : null;
        if (user is null) return ProfileShared.NoSession;
        var changed = await users.ChangePasswordAsync(user, c.CurrentPassword, c.NewPassword);
        if (!changed.Succeeded)
            return changed.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch))
                ? Error.Validation("profile.wrong_password", "La contraseña actual no es correcta.")
                : Error.Validation("profile.password_rules", "La nueva contraseña no cumple las reglas de seguridad.");
        var now = clock.GetUtcNow();
        foreach (var s in await db.Sessions.Where(s => s.UserId == user.Id && s.RevokedAt == null && s.Id != current.SessionId).ToListAsync(ct))
            s.Revoke(now, "Cambio de contraseña");
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class RevokeSessionHandler(ISystemDbContext db, ICurrentUser current, TimeProvider clock) : IHandler<RevokeSessionCommand, Done>
{
    public async Task<Result<Done>> Handle(RevokeSessionCommand c, CancellationToken ct)
    {
        if (current.UserId is not { } me) return ProfileShared.NoSession;
        var session = await db.Sessions.FirstOrDefaultAsync(s => s.Id == c.SessionId && s.UserId == me, ct);
        if (session is null) return Error.NotFound("profile.session_not_found", "No encontramos esa sesión.");
        if (session.Id == current.SessionId) return Error.Validation("profile.current_session", "Para cerrar esta sesión usa «Cerrar sesión».");
        session.Revoke(clock.GetUtcNow(), "Cerrada desde el perfil");
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class RevokeOtherSessionsHandler(ISystemDbContext db, ICurrentUser current, TimeProvider clock) : IHandler<RevokeOtherSessionsCommand, Done>
{
    public async Task<Result<Done>> Handle(RevokeOtherSessionsCommand c, CancellationToken ct)
    {
        if (current.UserId is not { } me) return ProfileShared.NoSession;
        var now = clock.GetUtcNow();
        foreach (var s in await db.Sessions.Where(s => s.UserId == me && s.RevokedAt == null && s.Id != current.SessionId).ToListAsync(ct))
            s.Revoke(now, "Cerrada desde el perfil");
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}
