using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Nexo.Application.Common;
using Nexo.Application.Identity;
using Nexo.Application.Platform;
using Nexo.Infrastructure.Services;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;

namespace Nexo.Infrastructure.Identity;

/// <summary>Crea sesiones, emite tokens y arma la información de sesión que consume el cliente.</summary>
internal sealed class SessionIssuer(
    ISystemDbContext db, ISecureTokens tokens, AccessTokenFactory accessTokens, TimeProvider clock, IOptions<JwtOptions> options, IOptionsSnapshot<SupportOptions> supportOptions, IPlatformSettings settings, IFileStore store)
{
    public async Task<AuthResult> StartAsync(AppUser user, Guid? companyId, SupportAccessGrant? grant, ClientInfo client,
        CancellationToken ct, bool passwordEntered = false)
    {
        var now = clock.GetUtcNow();
        var (refresh, hash) = tokens.Generate();
        var lifetime = grant is not null ? grant.ExpiresAt - now : TimeSpan.FromDays(options.Value.RefreshTokenDays);
        var session = UserSession.Start(user.Id, companyId, hash, now, lifetime, client.UserAgent, client.IpAddress, grant?.Id);
        if (passwordEntered) session.ConfirmPassword(now);
        db.Sessions.Add(session);

        CompanyRole? role = null;
        if (companyId is { } id && grant is null)
        {
            var membership = await db.Memberships.FirstAsync(m => m.CompanyId == id && m.UserId == user.Id, ct);
            membership.RegisterAccess(now);
            role = membership.Role;
            user.LastCompanyId = id;
        }
        user.LastLoginAt = now;
        await db.SaveChangesAsync(ct);

        var description = await DescribeAsync(user, session, ct);
        var (access, expires) = accessTokens.Create(user, session, description.Workspace?.Role ?? role, description.Permissions, description.Support);
        return new AuthResult(access, expires, refresh, session.ExpiresAt, description);
    }

    /// <summary>Nuevo access token para una sesión existente (rotación, cambio de empresa o reintento).</summary>
    public async Task<AuthResult> ContinueAsync(AppUser user, UserSession session, string? newRefreshToken, CancellationToken ct)
    {
        CompanyRole? role = null;
        if (session.CompanyId is { } id && session.SupportGrantId is null)
            role = await db.Memberships.Where(m => m.CompanyId == id && m.UserId == user.Id).Select(m => (CompanyRole?)m.Role)
                .FirstOrDefaultAsync(ct);
        var description = await DescribeAsync(user, session, ct);
        var (access, expires) = accessTokens.Create(user, session, description.Workspace?.Role ?? role, description.Permissions, description.Support);
        return new AuthResult(access, expires, newRefreshToken, session.ExpiresAt, description);
    }

    public async Task<SessionDto> DescribeAsync(AppUser user, UserSession session, CancellationToken ct)
    {
        var memberships = await db.Memberships.AsNoTracking()
            .Where(m => m.UserId == user.Id && m.Status == MembershipStatus.Active).ToListAsync(ct);
        var companyIds = memberships.Select(m => m.CompanyId).Append(session.CompanyId ?? Guid.Empty).Distinct().ToList();
        var companies = await db.Companies.AsNoTracking().Where(c => companyIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);

        var workspaces = memberships
            .Where(m => companies.ContainsKey(m.CompanyId) && companies[m.CompanyId].Status is not (CompanyStatus.Pending or CompanyStatus.Archived))
            .Select(m =>
            {
                var c = companies[m.CompanyId];
                return new WorkspaceDto(c.Id, c.Name, c.Slug, m.Role, RoleNames.Spanish(m.Role), c.LogoInitials, c.LogoBackground, c.Status);
            })
            .OrderBy(w => w.Name).ToList();

        CurrentWorkspace? current = null;
        SupportInfo? support = null;
        IReadOnlyList<string> permissions = [];
        if (session.CompanyId is { } companyId && companies.TryGetValue(companyId, out var company))
        {
            var branchCount = await db.Branches.CountAsync(branch => branch.CompanyId == companyId && branch.IsActive, ct);
            if (session.SupportGrantId is { } grantId)
            {
                var grant = await db.SupportGrants.AsNoTracking().FirstAsync(g => g.Id == grantId, ct);
                support = new SupportInfo(grant.Id, grant.Reason, grant.Ticket, grant.StartedAt, grant.ExpiresAt, grant.AsOwner, supportOptions.Value.ExtensionMinutes,
                    Math.Max(0, (int)Math.Ceiling((grant.ExpiresAt - clock.GetUtcNow()).TotalSeconds)));
                CompanyRole? accessRole = grant.AsOwner ? CompanyRole.CompanyOwner : null;
                var accessPermissions = accessRole is { } role ? RolePermissions.Flatten(role) : RolePermissions.FlattenSupport();
                permissions = [.. accessPermissions.Where(p => p.EndsWith(".View", StringComparison.Ordinal) &&
                    company.Allows(p))];
                var accessName = grant.AsOwner ? "Propietario (acceso auditado)" : "Soporte auditado";
                current = new CurrentWorkspace(company.Id, company.Name, company.Slug, company.LogoInitials, company.LogoBackground, accessRole,
                    accessName, company.CardSurchargePercent, company.TimeZone, company.Currency, company.City, branchCount, Features(company));
            }
            else if (memberships.FirstOrDefault(m => m.CompanyId == companyId) is { } membership)
            {
                permissions = [.. RolePermissions.Effective(membership.Role, company.ReadTechnicalPreferences().MemberPermissionOverrides?.GetValueOrDefault(user.Id)).Where(company.Allows)];
                current = new CurrentWorkspace(company.Id, company.Name, company.Slug, company.LogoInitials, company.LogoBackground,
                    membership.Role, RoleNames.Spanish(membership.Role), company.CardSurchargePercent, company.TimeZone, company.Currency, company.City, branchCount, Features(company));
            }
        }

        var localDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(clock.GetUtcNow(), "America/Guayaquil").DateTime);
        var countOnly = session.CompanyId is { } id && session.SupportGrantId is null &&
            await db.InventoryCounts.AnyAsync(c => c.CompanyId == id && c.CounterUserId == user.Id && c.ScheduledFor == localDay && c.Status != Nexo.Domain.Inventory.CountStatus.Cancelled, ct);
        return new SessionDto(
            new SessionUser(user.Id, user.FullName, user.Email ?? "", user.Initials, user.IsPlatformAdmin, user.TwoFactorEnabled,
                await store.PhotoAsync(user.ProfilePhoto, user.ProfilePhotoKey, ct)),
            workspaces, current, permissions, support, countOnly, await RulesAsync(user, session, current?.Role == CompanyRole.CompanyOwner, ct));
    }

    private async Task<SessionRules> RulesAsync(AppUser user, UserSession session, bool owner, CancellationToken ct)
    {
        var from = user.TwoFactorEnabled ? null : PlatformAccessRules.TwoFactorFrom(settings, user.IsPlatformAdmin, owner && session.SupportGrantId is null);
        var security = settings.Read<SecuritySettings>();
        int? idle = !settings.IsSaved<SecuritySettings>() || session.SupportGrantId is not null ? null : session.CompanyId is null ? security.IdleMinutes : security.CompanyIdleMinutes;
        var preferences = user.IsPlatformAdmin
            ? await PersonalSettings.ReadAsync<PlatformPreferences>((Persistence.NexoDbContext)db, user.Id, ct) : null;
        return new(from is { } date && DateRules.Today(clock) >= date, from, idle, preferences);
    }

    private static IReadOnlyList<PlanModule> Features(Company company) => [.. Enum.GetValues<PlanModule>().Where(f => company.Plan?.Includes(f) ?? true)];

    /// <summary>Comprueba que la sesión sigue pudiendo operar en su empresa (membresía activa y empresa activa, o soporte vigente).</summary>
    public async Task<Error?> CheckWorkspaceAsync(UserSession session, CancellationToken ct)
    {
        if (session.CompanyId is not { } companyId) return null;
        var now = clock.GetUtcNow();
        if (session.SupportGrantId is { } grantId)
        {
            var grant = await db.SupportGrants.AsNoTracking().FirstOrDefaultAsync(g => g.Id == grantId, ct);
            return grant is not null && grant.IsActive(now) &&
                await db.Companies.AnyAsync(c => c.Id == companyId && c.Status != CompanyStatus.Archived, ct)
                ? null
                : Error.Unauthorized("support.expired", "El acceso de soporte terminó.");
        }

        var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == companyId, ct);
        if (company is null || company.Status != CompanyStatus.Active)
            return Error.Forbidden("company.suspended",
                $"El espacio de {company?.Name ?? "la empresa"} no está activo. Contacta al administrador de la plataforma.");
        var active = await db.Memberships.AnyAsync(m => m.CompanyId == companyId && m.UserId == session.UserId &&
                                                         m.Status == MembershipStatus.Active, ct);
        return active ? null : Error.Forbidden("membership.inactive", "Ya no tienes acceso a este espacio de trabajo.");
    }
}

/// <summary>Valida en cada petición que la sesión del access token siga vigente (revocación inmediata).</summary>
public sealed class SessionValidator(ISystemDbContext db, TimeProvider clock)
{
    public async Task<bool> IsValidAsync(Guid sessionId, Guid? companyId, CancellationToken ct)
    {
        var session = await db.Sessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sessionId, ct);
        if (session is null || !session.IsActive(clock.GetUtcNow()) || session.CompanyId != companyId) return false;
        if (companyId is null) return true;

        if (session.SupportGrantId is { } grantId)
            return await db.SupportGrants.AnyAsync(g => g.Id == grantId && g.EndedAt == null && g.ExpiresAt > clock.GetUtcNow(), ct) &&
                await db.Companies.AnyAsync(c => c.Id == companyId && c.Status != CompanyStatus.Archived, ct);

        return await db.Memberships.AnyAsync(m => m.CompanyId == companyId && m.UserId == session.UserId &&
                                                   m.Status == MembershipStatus.Active, ct) &&
               await db.Companies.AnyAsync(c => c.Id == companyId && c.Status == CompanyStatus.Active, ct);
    }
}
