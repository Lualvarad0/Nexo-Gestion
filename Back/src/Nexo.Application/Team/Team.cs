using System.Globalization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Identity;

using Nexo.Application.Purchasing;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Domain.Team;

namespace Nexo.Application.Team;

public sealed record TeamRef(Guid Id, string Name);

public sealed record MemberDto(
    Guid UserId, string FullName, string Email, string Initials, CompanyRole Role, string RoleName, IReadOnlyList<TeamRef> Branches,
    IReadOnlyList<TeamRef> Teams, Guid? SupervisorId, string? Supervisor, string? JobTitle, MembershipStatus Status, DateTimeOffset? LastAccessAt,
    bool IsOwner, bool IsMe);

public sealed record ListMembersQuery(MembershipStatus? Status);

public sealed record WorkTeamDto(Guid Id, string Name, Guid BranchId, string Branch, Guid SupervisorId, string Supervisor, IReadOnlyList<TeamRef> Members);

public sealed record ListTeamsQuery;

public sealed record SaveTeamCommand(string Name, Guid BranchId, Guid SupervisorUserId, IReadOnlyList<Guid> MemberIds)
{
    public Guid? Id { get; init; }
}

public sealed record DeleteTeamCommand(Guid Id);

public sealed record ChangeMemberRoleCommand(CompanyRole Role)
{
    public Guid UserId { get; init; }
}

public sealed record UpdateMemberAssignmentCommand(IReadOnlyList<Guid> BranchIds, Guid? SupervisorUserId, string? JobTitle, IReadOnlyList<Guid>? TeamIds)
{
    public Guid UserId { get; init; }
}

public sealed record SetMemberStatusCommand(bool Active)
{
    public Guid UserId { get; init; }
}

public sealed record MemberInvitationDto(
    Guid Id, string Email, string FullName, CompanyRole Role, string RoleName, IReadOnlyList<string> Branches, DateTimeOffset SentAt,
    DateTimeOffset ExpiresAt, InvitationStatus Status, string? InvitedBy);

public sealed record ListMemberInvitationsQuery;

public sealed record InviteMembersCommand(IReadOnlyList<string> Emails, string? FullName, CompanyRole Role, IReadOnlyList<Guid> BranchIds, string? Message);

public sealed record InviteResult(IReadOnlyList<string> Sent, IReadOnlyList<string> Skipped);

public sealed record ResendMemberInvitationCommand(Guid Id);

public sealed record RevokeMemberInvitationCommand(Guid Id);

public sealed record TeamSummary(
    int Active, int Inactive, int PendingInvitations, int ExpiredInvitations, int Teams, int Branches,
    IReadOnlyList<NamedAmount> ByRole, IReadOnlyList<NamedAmount> ByBranch, IReadOnlyList<NamedAmount> AcceptedByMonth);

public sealed record TeamSummaryQuery(Guid? BranchId);

public sealed record RolePermissionRow(CompanyRole Role, string RoleName, IReadOnlyDictionary<Module, PermissionAction> Modules);

public sealed record ListRolePermissionsQuery;

public sealed record TeamOptions(IReadOnlyList<TeamRef> Branches, IReadOnlyList<TeamRef> People, IReadOnlyList<TeamRef> Teams,
    IReadOnlyList<RoleOption> Roles, InvitationQuota Quota);

public sealed record RoleOption(CompanyRole Role, string Name, bool Assignable);

public sealed record TeamOptionsQuery;

internal static class TeamShared
{
    public static Error NotMember => Error.NotFound("team.member_not_found", "No encontramos a esa persona en la empresa.");

    public static void Audit(IAppDbContext db, ICurrentUser user, DateTimeOffset now, AuditCategory category, Guid companyId, string action, string description,
        AuditDetail? detail = null, Guid? member = null) =>
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Company, category, companyId, now, user.UserId, user.Name, action, description, "Membership",
            member?.ToString(), detail: detail));

    public static async Task<string> NameAsync(IUserDirectory users, Guid userId, CancellationToken ct) =>
        (await users.GetAsync([userId], ct)).TryGetValue(userId, out var person) ? person.FullName : "un colaborador";

    /// <summary>Quién puede asignar un rol: nadie asigna «Propietario»; «Administrador» solo lo asigna el propietario o un administrador.</summary>
    public static bool CanAssign(ICurrentUser user, CompanyRole role) =>
        role != CompanyRole.CompanyOwner &&
        (role != CompanyRole.CompanyAdmin || user.Role is CompanyRole.CompanyOwner or CompanyRole.CompanyAdmin || user.IsSupportSession);

    public static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch { 0 => "?", 1 => parts[0][..1].ToUpperInvariant(), _ => string.Concat(parts[0][0], parts[1][0]).ToUpperInvariant() };
    }

    public static async Task<Result<CompanyMembership>> EditableAsync(IAppDbContext db, ICurrentUser user, Guid userId, CancellationToken ct)
    {
        var m = await db.Memberships.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (m is null) return NotMember;
        if (m.Role == CompanyRole.CompanyOwner) return Error.Forbidden("team.owner_locked", "El propietario de la empresa no se puede modificar desde aquí.");
        if (m.UserId == user.UserId) return Error.Validation("team.self", "No puedes cambiar tu propio rol ni tu estado.");
        if (m.Role == CompanyRole.CompanyAdmin && !CanAssign(user, CompanyRole.CompanyAdmin))
            return Error.Forbidden("team.admin_locked", "Solo el propietario o un administrador pueden modificar a otro administrador.");
        return m;
    }
}

internal sealed class ListMembersHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, ICurrentUser user)
    : IHandler<ListMembersQuery, IReadOnlyList<MemberDto>>
{
    public async Task<Result<IReadOnlyList<MemberDto>>> Handle(ListMembersQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var query = db.Memberships.AsNoTracking();
        if (q.Status is { } status) query = query.Where(m => m.Status == status);
        var members = await query.ToListAsync(ct);
        var people = await users.GetAsync(members.Select(m => m.UserId).Concat(members.Where(m => m.SupervisorUserId != null).Select(m => m.SupervisorUserId!.Value)), ct);
        var branches = await db.Branches.ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var teams = await db.Teams.AsNoTracking().Include(t => t.Members).ToListAsync(ct);
        return Result.Success<IReadOnlyList<MemberDto>>([.. members.Where(m => people.ContainsKey(m.UserId)).Select(m =>
        {
            var p = people[m.UserId];
            return new MemberDto(m.UserId, p.FullName, p.Email, TeamShared.Initials(p.FullName), m.Role, RoleNames.Spanish(m.Role),
                [.. m.BranchIds.Where(branches.ContainsKey).Select(b => new TeamRef(b, branches[b]))],
                [.. teams.Where(t => t.Members.Any(x => x.UserId == m.UserId) || t.SupervisorUserId == m.UserId).Select(t => new TeamRef(t.Id, t.Name))],
                m.SupervisorUserId, m.SupervisorUserId is { } s && people.TryGetValue(s, out var sup) ? sup.FullName : null, m.JobTitle, m.Status,
                m.LastAccessAt, m.Role == CompanyRole.CompanyOwner, m.UserId == user.UserId);
        }).OrderBy(m => m.Role).ThenBy(m => m.FullName)]);
    }
}

internal sealed class TeamOptionsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, ICurrentUser user, TimeProvider clock)
    : IHandler<TeamOptionsQuery, TeamOptions>
{
    public async Task<Result<TeamOptions>> Handle(TeamOptionsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var active = await db.Memberships.Where(m => m.Status == MembershipStatus.Active).Select(m => m.UserId).ToListAsync(ct);
        var people = await users.GetAsync(active, ct);
        var company = await db.Companies.SingleAsync(c => c.Id == tenant.CompanyId, ct);
        return new TeamOptions(
            await db.Branches.OrderBy(b => b.Name).Select(b => new TeamRef(b.Id, b.Name)).ToListAsync(ct),
            [.. people.Values.OrderBy(p => p.FullName).Select(p => new TeamRef(p.Id, p.FullName))],
            await db.Teams.OrderBy(t => t.Name).Select(t => new TeamRef(t.Id, t.Name)).ToListAsync(ct),
            [.. Enum.GetValues<CompanyRole>().Select(r => new RoleOption(r, RoleNames.Spanish(r), TeamShared.CanAssign(user, r)))], await InvitationQuota.Read(db, company, clock.GetUtcNow(), ct));
    }
}

internal sealed class ChangeMemberRoleHandler(IAppDbContext db, ISystemDbContext sys, ICurrentUser user, TimeProvider clock, IUserDirectory users) : IHandler<ChangeMemberRoleCommand, Done>
{
    public async Task<Result<Done>> Handle(ChangeMemberRoleCommand c, CancellationToken ct)
    {
        if (!TeamShared.CanAssign(user, c.Role)) return Error.Forbidden("team.role_forbidden", "No puedes asignar ese rol.");
        var found = await TeamShared.EditableAsync(db, user, c.UserId, ct);
        if (found.IsFailure) return found.Error!;
        var m = found.Value;
        var previous = m.Role;
        m.ChangeRole(c.Role);
        TeamShared.Audit(db, user, clock.GetUtcNow(), AuditCategory.Security, m.CompanyId, "member.role_changed",
            $"Cambió el rol de un colaborador de {RoleNames.Spanish(previous)} a {RoleNames.Spanish(c.Role)}", new AuditDetail
            {
                Object = await TeamShared.NameAsync(users, m.UserId, ct),
                Changes = [new("Rol", RoleNames.Spanish(previous), RoleNames.Spanish(c.Role))],
            }, m.UserId);
        // Las sesiones abiertas guardan el rol en el token: se cierran para que el cambio aplique de inmediato.
        foreach (var s in await sys.Sessions.Where(s => s.UserId == m.UserId && s.CompanyId == m.CompanyId && s.RevokedAt == null).ToListAsync(ct))
            s.Revoke(clock.GetUtcNow(), "Cambio de rol");
        await db.SaveChangesAsync(ct);
        await sys.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class UpdateMemberAssignmentHandler(IAppDbContext db, ICurrentUser user) : IHandler<UpdateMemberAssignmentCommand, Done>
{
    public async Task<Result<Done>> Handle(UpdateMemberAssignmentCommand c, CancellationToken ct)
    {
        var m = await db.Memberships.FirstOrDefaultAsync(x => x.UserId == c.UserId, ct);
        if (m is null) return TeamShared.NotMember;
        if (m.Role == CompanyRole.CompanyOwner && user.Role != CompanyRole.CompanyOwner)
            return Error.Forbidden("team.owner_locked", "Solo el propietario modifica sus propios datos.");
        var branchIds = c.BranchIds.Distinct().ToList();
        if (await db.Branches.CountAsync(b => branchIds.Contains(b.Id), ct) != branchIds.Count)
            return Error.Validation("team.branch", "Una de las sucursales no existe.");
        if (c.SupervisorUserId is { } sup && !await db.Memberships.AnyAsync(x => x.UserId == sup && x.Status == MembershipStatus.Active, ct))
            return Error.Validation("team.supervisor", "El responsable no es un colaborador activo.");
        m.Assign(branchIds, c.SupervisorUserId, c.JobTitle);
        if (c.TeamIds is { } teamIds)
        {
            foreach (var team in await db.Teams.Include(t => t.Members).ToListAsync(ct))
            {
                var members = team.Members.Select(x => x.UserId).Where(id => id != c.UserId).ToList();
                if (teamIds.Contains(team.Id)) members.Add(c.UserId);
                team.Update(team.Name, team.BranchId, team.SupervisorUserId, members);
            }
        }
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class SetMemberStatusHandler(IAppDbContext db, ISystemDbContext sys, ICurrentUser user, TimeProvider clock, ITenantContext tenant, IInvitationQuotaLock quotaLock, IUserDirectory users) : IHandler<SetMemberStatusCommand, Done>
{
    public async Task<Result<Done>> Handle(SetMemberStatusCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        await using var quotaTx = await quotaLock.AcquireAsync(db, companyId, ct);
        var found = await TeamShared.EditableAsync(db, user, c.UserId, ct);
        if (found.IsFailure) return found.Error!;
        var m = found.Value;
        var now = clock.GetUtcNow();
        if (c.Active)
        {
            if (!m.IsActive)
            {
                var company = await db.Companies.SingleAsync(x => x.Id == companyId, ct);
                if (!(await InvitationQuota.Read(db, company, now, ct)).Allows(1)) return InvitationQuota.Full;
            }
            m.Reactivate();
        }
        else
        {
            m.Deactivate();
            foreach (var s in await sys.Sessions.Where(s => s.UserId == m.UserId && s.CompanyId == m.CompanyId && s.RevokedAt == null).ToListAsync(ct))
                s.Revoke(now, "Usuario desactivado");
        }
        TeamShared.Audit(db, user, now, AuditCategory.Security, m.CompanyId, c.Active ? "member.reactivated" : "member.deactivated",
            c.Active ? "Reactivó a un colaborador" : "Desactivó a un colaborador", new AuditDetail
            {
                Object = await TeamShared.NameAsync(users, m.UserId, ct),
                Changes = [new("Acceso", c.Active ? "Inactivo" : "Activo", c.Active ? "Activo" : "Inactivo")],
            }, m.UserId);
        await db.SaveChangesAsync(ct);
        await sys.SaveChangesAsync(ct);
        await quotaTx.CommitAsync(ct);
        return new Done();
    }
}

internal sealed class ListTeamsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users) : IHandler<ListTeamsQuery, IReadOnlyList<WorkTeamDto>>
{
    public async Task<Result<IReadOnlyList<WorkTeamDto>>> Handle(ListTeamsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var teams = await db.Teams.AsNoTracking().Include(t => t.Members).OrderBy(t => t.Name).ToListAsync(ct);
        var active = (await db.Memberships.Where(m => m.Status == MembershipStatus.Active).Select(m => m.UserId).ToListAsync(ct)).ToHashSet();
        var people = await users.GetAsync(teams.SelectMany(t => t.Members.Select(m => m.UserId).Append(t.SupervisorUserId)), ct);
        var branches = await db.Branches.ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        string Name(Guid id) => people.TryGetValue(id, out var p) ? p.FullName : "Usuario";
        return Result.Success<IReadOnlyList<WorkTeamDto>>([.. teams.Select(t => new WorkTeamDto(t.Id, t.Name, t.BranchId, branches.GetValueOrDefault(t.BranchId, "Sucursal"),
            t.SupervisorUserId, Name(t.SupervisorUserId),
            [.. t.Members.Where(m => active.Contains(m.UserId)).Select(m => new TeamRef(m.UserId, Name(m.UserId))).OrderBy(m => m.Name)]))]);
    }
}

internal sealed class SaveTeamValidator : AbstractValidator<SaveTeamCommand>
{
    public SaveTeamValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Escribe el nombre del equipo.").MaximumLength(80);
        RuleFor(x => x.BranchId).NotEmpty().WithMessage("Elige la sucursal.");
        RuleFor(x => x.SupervisorUserId).NotEmpty().WithMessage("Elige al supervisor.");
    }
}

internal sealed class SaveTeamHandler(IAppDbContext db, ITenantContext tenant) : IHandler<SaveTeamCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SaveTeamCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        if (!await db.Branches.AnyAsync(b => b.Id == c.BranchId, ct)) return Error.Validation("team.branch", "La sucursal no existe.");
        var people = c.MemberIds.Append(c.SupervisorUserId).Distinct().ToList();
        if (await db.Memberships.CountAsync(m => people.Contains(m.UserId) && m.Status == MembershipStatus.Active, ct) != people.Count)
            return Error.Validation("team.people", "Uno de los integrantes no es colaborador activo.");
        if (await db.Teams.AnyAsync(t => t.Name == c.Name.Trim() && t.Id != c.Id, ct))
            return Error.Conflict("team.duplicated", "Ya existe un equipo con ese nombre.");
        if (c.Id is { } id)
        {
            var team = await db.Teams.Include(t => t.Members).FirstOrDefaultAsync(t => t.Id == id, ct);
            if (team is null) return Error.NotFound("team.not_found", "No encontramos el equipo.");
            var updated = team.Update(c.Name, c.BranchId, c.SupervisorUserId, c.MemberIds);
            if (updated.IsFailure) return updated.Error!;
            await db.SaveChangesAsync(ct);
            return team.Id;
        }
        var created = WorkTeam.Create(companyId, c.Name, c.BranchId, c.SupervisorUserId, c.MemberIds);
        if (created.IsFailure) return created.Error!;
        db.Teams.Add(created.Value);
        await db.SaveChangesAsync(ct);
        return created.Value.Id;
    }
}

internal sealed class DeleteTeamHandler(IAppDbContext db) : IHandler<DeleteTeamCommand, Done>
{
    public async Task<Result<Done>> Handle(DeleteTeamCommand c, CancellationToken ct)
    {
        var team = await db.Teams.FirstOrDefaultAsync(t => t.Id == c.Id, ct);
        if (team is null) return Error.NotFound("team.not_found", "No encontramos el equipo.");
        db.Teams.Remove(team);
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class ListMemberInvitationsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, TimeProvider clock)
    : IHandler<ListMemberInvitationsQuery, IReadOnlyList<MemberInvitationDto>>
{
    public async Task<Result<IReadOnlyList<MemberInvitationDto>>> Handle(ListMemberInvitationsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var now = clock.GetUtcNow();
        var list = await db.Invitations.AsNoTracking().Where(i => i.Kind == InvitationKind.Member).OrderByDescending(i => i.SentAt).ToListAsync(ct);
        var branches = await db.Branches.ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var people = await users.GetAsync(list.Where(i => i.InvitedByUserId != null).Select(i => i.InvitedByUserId!.Value), ct);
        return Result.Success<IReadOnlyList<MemberInvitationDto>>([.. list.Select(i => new MemberInvitationDto(i.Id, i.Email, i.FullName, i.Role,
            RoleNames.Spanish(i.Role), [.. i.BranchIds.Where(branches.ContainsKey).Select(b => branches[b])], i.SentAt, i.ExpiresAt, i.EffectiveStatus(now),
            i.InvitedByUserId is { } by && people.TryGetValue(by, out var p) ? p.FullName : null))]);
    }
}

internal sealed class InviteMembersValidator : AbstractValidator<InviteMembersCommand>
{
    public InviteMembersValidator()
    {
        RuleFor(x => x.Emails).NotEmpty().WithMessage("Escribe al menos un correo.");
        RuleFor(x => x.Emails.Count).LessThanOrEqualTo(20).WithMessage("Invita hasta 20 personas a la vez.");
        RuleForEach(x => x.Emails).EmailAddress().WithMessage("Revisa los correos: «{PropertyValue}» no es válido.");
        RuleFor(x => x.BranchIds).NotEmpty().WithMessage("Elige al menos una sucursal.");
        RuleFor(x => x.Message).MaximumLength(1000);
    }
}

/// <summary>Invita colaboradores a la empresa activa con un rol y sucursales; cada persona recibe su propio enlace.</summary>
internal sealed class InviteMembersHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, IUserDirectory users, TimeProvider clock,
    ISecureTokens tokens, IAppLinks links, IEmailSender email, IInvitationQuotaLock quotaLock) : IHandler<InviteMembersCommand, InviteResult>
{
    public async Task<Result<InviteResult>> Handle(InviteMembersCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        if (!TeamShared.CanAssign(user, c.Role)) return Error.Forbidden("team.role_forbidden", "No puedes invitar con ese rol.");
        if (await db.Branches.CountAsync(b => c.BranchIds.Contains(b.Id), ct) != c.BranchIds.Distinct().Count())
            return Error.Validation("team.branch", "Una de las sucursales no existe.");
        await using var quotaTx = await quotaLock.AcquireAsync(db, companyId, ct);
        var company = await db.Companies.FirstAsync(x => x.Id == companyId, ct);
        var now = clock.GetUtcNow();
        var emails = c.Emails.Select(e => e.Trim().ToLowerInvariant()).Where(e => e.Length > 0).Distinct().ToList();
        var memberIds = await db.Memberships.Where(m => m.Status == MembershipStatus.Active).Select(m => m.UserId).ToListAsync(ct);
        var memberEmails = (await users.GetAsync(memberIds, ct)).Values.Select(u => u.Email.ToLowerInvariant()).ToHashSet();
        var pending = await db.Invitations.Where(i => i.Kind == InvitationKind.Member && i.Status == InvitationStatus.Pending && emails.Contains(i.Email)).ToListAsync(ct);

        var quota = await InvitationQuota.Read(db, company, now, ct);
        var newReservations = emails.Count(address => !memberEmails.Contains(address) &&
            !pending.Any(i => i.Email == address && i.EffectiveStatus(now) == InvitationStatus.Pending));
        if (!quota.Allows(newReservations)) return InvitationQuota.Full;

        var sent = new List<(Invitation Invitation, string Token)>();
        var skipped = new List<string>();
        foreach (var address in emails)
        {
            if (memberEmails.Contains(address)) { skipped.Add($"{address} ya es parte del equipo"); continue; }
            foreach (var old in pending.Where(i => i.Email == address)) old.Revoke(now);
            var (token, hash) = tokens.Generate();
            var name = emails.Count == 1 && !string.IsNullOrWhiteSpace(c.FullName) ? c.FullName.Trim() : address.Split('@')[0];
            var invitation = Invitation.Create(companyId, InvitationKind.Member, address, name, c.Role, c.BranchIds, hash, now, user.UserId, c.Message);
            db.Invitations.Add(invitation);
            sent.Add((invitation, token));
        }
        if (sent.Count > 0)
            TeamShared.Audit(db, user, now, AuditCategory.Administrative, companyId, "member.invited",
                $"Invitó a {string.Join(", ", sent.Select(s => s.Invitation.Email))} como {RoleNames.Spanish(c.Role)}");
        await db.SaveChangesAsync(ct);
        await quotaTx.CommitAsync(ct);

        var branchNames = await db.Branches.Where(b => c.BranchIds.Contains(b.Id)).Select(b => b.Name).ToListAsync(ct);
        foreach (var (invitation, token) in sent)
            await MemberInvitationEmail.SendAsync(email, links, company, invitation, token, user.Name, branchNames, ct);
        return new InviteResult([.. sent.Select(s => s.Invitation.Email)], skipped);
    }
}

internal static class MemberInvitationEmail
{
    public static Task SendAsync(IEmailSender email, IAppLinks links, Company company, Invitation invitation, string token, string invitedBy,
        IReadOnlyList<string> branches, CancellationToken ct)
    {
        var expires = invitation.ExpiresAt.ToOffset(TimeSpan.FromHours(-5)).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        var role = RoleNames.Spanish(invitation.Role);
        return email.SendAsync(new EmailMessage(invitation.Email, $"{invitedBy} te invitó a {company.Name} en Nexo Gestión",
            $"Únete al equipo de {company.Name}",
            [$"{invitedBy} te invitó a trabajar en el espacio de {company.Name} como {role.ToLowerInvariant()}.",
             "Crea tu contraseña para empezar. Si ya tienes una cuenta en Nexo Gestión, usa la misma."])
        {
            Preheader = $"Tu invitación vence el {expires}.",
            Greeting = "Hola:",
            ActionText = "Aceptar invitación",
            ActionUrl = links.Invitation(token),
            Details = [new EmailDetail("Empresa", company.Name), new EmailDetail("Rol", role), new EmailDetail("Sucursales", string.Join(", ", branches)),
                new EmailDetail("Vence", $"{expires} (hora de Ecuador)")],
            Note = invitation.Message,
            Brand = new EmailBrand(company.Name, company.LogoInitials, company.LogoBackground),
            Footnote = "El enlace es personal y de un solo uso. Si no esperabas esta invitación, ignora este correo.",
        }, ct);
    }
}

/// <summary>Reenvía una invitación pendiente o vencida: la anterior deja de funcionar y se envía un enlace nuevo con 7 días de vigencia.</summary>
internal sealed class ResendMemberInvitationHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, TimeProvider clock, ISecureTokens tokens,
    IAppLinks links, IEmailSender email, IInvitationQuotaLock quotaLock) : IHandler<ResendMemberInvitationCommand, Done>
{
    public async Task<Result<Done>> Handle(ResendMemberInvitationCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        await using var quotaTx = await quotaLock.AcquireAsync(db, companyId, ct);
        var old = await db.Invitations.FirstOrDefaultAsync(i => i.Id == c.Id && i.Kind == InvitationKind.Member, ct);
        if (old is null) return Error.NotFound("invitation.not_found", "No encontramos la invitación.");
        var now = clock.GetUtcNow();
        if (old.EffectiveStatus(now) is InvitationStatus.Accepted or InvitationStatus.Revoked)
            return Error.Conflict("invitation.closed", "Solo se reenvían invitaciones pendientes o vencidas.");
        if (!TeamShared.CanAssign(user, old.Role)) return Error.Forbidden("team.role_forbidden", "No puedes invitar con ese rol.");
        var company = await db.Companies.FirstAsync(x => x.Id == companyId, ct);
        var quota = await InvitationQuota.Read(db, company, now, ct);
        if (!quota.Allows(old.EffectiveStatus(now) == InvitationStatus.Pending ? 0 : 1)) return InvitationQuota.Full;
        old.Revoke(now);
        var (token, hash) = tokens.Generate();
        var invitation = Invitation.Create(companyId, InvitationKind.Member, old.Email, old.FullName, old.Role, old.BranchIds, hash, now, user.UserId, old.Message);
        db.Invitations.Add(invitation);
        await db.SaveChangesAsync(ct);
        await quotaTx.CommitAsync(ct);
        var branches = await db.Branches.Where(b => old.BranchIds.Contains(b.Id)).Select(b => b.Name).ToListAsync(ct);
        await MemberInvitationEmail.SendAsync(email, links, company, invitation, token, user.Name, branches, ct);
        return new Done();
    }
}

internal sealed class RevokeMemberInvitationHandler(IAppDbContext db, ITenantContext tenant, TimeProvider clock, IInvitationQuotaLock quotaLock) : IHandler<RevokeMemberInvitationCommand, Done>
{
    public async Task<Result<Done>> Handle(RevokeMemberInvitationCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        await using var quotaTx = await quotaLock.AcquireAsync(db, companyId, ct);
        var invitation = await db.Invitations.FirstOrDefaultAsync(i => i.Id == c.Id && i.Kind == InvitationKind.Member, ct);
        if (invitation is null) return Error.NotFound("invitation.not_found", "No encontramos la invitación.");
        var revoked = invitation.Revoke(clock.GetUtcNow());
        if (revoked.IsFailure) return revoked.Error!;
        await db.SaveChangesAsync(ct);
        await quotaTx.CommitAsync(ct);
        return new Done();
    }
}

internal sealed class TeamSummaryHandler(IAppDbContext db, ITenantContext tenant, TimeProvider clock) : IHandler<TeamSummaryQuery, TeamSummary>
{
    public async Task<Result<TeamSummary>> Handle(TeamSummaryQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var now = clock.GetUtcNow();
        var members = await db.Memberships.AsNoTracking().ToListAsync(ct);
        if (q.BranchId is { } branch) members = [.. members.Where(m => m.BranchIds.Count == 0 || m.BranchIds.Contains(branch))];
        var active = members.Where(m => m.Status == MembershipStatus.Active).ToList();
        var invitations = await db.Invitations.AsNoTracking().Where(i => i.Kind == InvitationKind.Member).ToListAsync(ct);
        var branches = await db.Branches.OrderBy(b => b.Name).ToListAsync(ct);
        var today = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(-5)).DateTime);
        return new TeamSummary(active.Count, members.Count - active.Count,
            invitations.Count(i => i.EffectiveStatus(now) == InvitationStatus.Pending), invitations.Count(i => i.EffectiveStatus(now) == InvitationStatus.Expired),
            await db.Teams.CountAsync(ct), branches.Count,
            [.. active.GroupBy(m => m.Role).OrderBy(g => g.Key).Select(g => new NamedAmount(RoleNames.Spanish(g.Key), g.Count()))],
            [.. branches.Select(b => new NamedAmount(b.Name, active.Count(m => m.BranchIds.Contains(b.Id))))],
            [.. Enumerable.Range(0, 6).Select(i => today.AddMonths(i - 5)).Select(d => new NamedAmount($"{d.Year}-{d.Month:D2}",
                invitations.Count(i => i.AcceptedAt is { } a && a.ToOffset(TimeSpan.FromHours(-5)).Year == d.Year && a.ToOffset(TimeSpan.FromHours(-5)).Month == d.Month)))]);
    }
}

internal sealed class ListRolePermissionsHandler : IHandler<ListRolePermissionsQuery, IReadOnlyList<RolePermissionRow>>
{
    public Task<Result<IReadOnlyList<RolePermissionRow>>> Handle(ListRolePermissionsQuery q, CancellationToken ct) =>
        Task.FromResult(Result.Success<IReadOnlyList<RolePermissionRow>>([.. Enum.GetValues<CompanyRole>().Select(r => new RolePermissionRow(r, RoleNames.Spanish(r),
            Enum.GetValues<Module>().ToDictionary(m => m, m => RolePermissions.For(r, m))))]));
}
