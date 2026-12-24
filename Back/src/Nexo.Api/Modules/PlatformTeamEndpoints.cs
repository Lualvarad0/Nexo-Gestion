using Nexo.Application.Settings;
using Nexo.Application.Team;
using System.Net.Mail;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Emails;
using Nexo.Application.Platform;
using Nexo.Application.Identity;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

internal static class PlatformTeamEndpoints
{
    private static readonly CompanyRole[] Operational =
        [CompanyRole.Technician, CompanyRole.Supervisor, CompanyRole.Inventory, CompanyRole.FieldStaff, CompanyRole.Sales];
    private sealed record RoleUpdate(CompanyRole ExpectedRole, CompanyRole Role, string? Reason);

    public static void MapPlatformTeam(this RouteGroupBuilder platform)
    {
        var team = platform.MapGroup("/companies/{company:guid}/team");
        team.MapGet("", Read);
        team.MapPut("/invitation-quota", SetQuota);
        team.MapPut("/modules", SetModules);
        team.MapPut("/archive", SetArchive);
        team.MapGet("/invitations", ReadInvitations);
        team.MapPost("/invitations", Invite);
        team.MapPut("/{member:guid}/status", SetStatus);
        team.MapPut("/{member:guid}/assignment", Assign);
        team.MapGet("/password-accounts", PasswordAccounts);
        team.MapPut("/{member:guid}/password", ResetPassword);
        team.MapPut("/{member:guid}/role", ChangeRole);
        team.MapPut("/{member:guid}/permissions", SetPermissions);
    }

    private static async Task<IResult> ReadInvitations(Guid company, ISystemDbContext db, IUserDirectory directory,
        ICurrentUser actor, TimeProvider clock, CancellationToken ct)
    {
        if (actor.IsSupportSession) return Results.Forbid();
        if (!await db.Companies.AnyAsync(c => c.Id == company, ct)) return Results.NotFound();
        var invitations = await db.Invitations.AsNoTracking().Where(i => i.CompanyId == company)
            .OrderByDescending(i => i.SentAt).ToListAsync(ct);
        var people = await directory.GetAsync(invitations.Select(i => i.InvitedByUserId).OfType<Guid>().Distinct(), ct);
        var now = clock.GetUtcNow();
        return Results.Ok(invitations.GroupBy(i => i.InvitedByUserId).Select(group => new
        {
            inviterId = group.Key,
            inviterName = group.Key is { } id ? people.GetValueOrDefault(id)?.FullName ?? "Usuario sin ficha" : "Remitente sin registro",
            peopleCount = group.Select(i => i.Email).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            invitations = group.Select(i => new
            {
                i.Id, i.FullName, i.Email, i.Kind, i.SentAt, i.AcceptedAt, status = i.EffectiveStatus(now),
                role = RoleNames.Spanish(i.Role),
            }),
        }));
    }

    private static async Task<IResult> Read(Guid company, ISystemDbContext db, IUserDirectory directory,
        ICurrentUser actor, TimeProvider clock, CancellationToken ct)
    {
        if (actor.IsSupportSession) return Results.Forbid();
        var workspace = await db.Companies.AsNoTracking().SingleOrDefaultAsync(c => c.Id == company, ct);
        if (workspace is null) return Results.NotFound();
        var members = await db.Memberships.AsNoTracking().Where(m =>
            m.CompanyId == company).ToListAsync(ct);
        var people = await directory.GetAsync(members.Select(m => m.UserId), ct);
        var now = clock.GetUtcNow();
        var exceptions = workspace.ReadTechnicalPreferences().MemberPermissionOverrides;
        return Results.Ok(new
        {
            editablePermissions = RolePermissions.EditableExceptions,
            modules = ModuleCatalog.All.Select(m => new { m.Module, m.Label, m.Description,
                enabled = workspace.UsesModule(m.Module), core = Company.CoreModules.Contains(m.Module), inPlan = workspace.InPlan(m.Module) }),
            company = new { workspace.Id, workspace.Name, workspace.LogoInitials, workspace.LogoBackground, workspace.Status },
            branches = await db.Branches.AsNoTracking().Where(b => b.CompanyId == company).OrderBy(b => b.Name).Select(b => new { b.Id, b.Name }).ToListAsync(ct),
            invitations = await db.Invitations.AsNoTracking().Where(i => i.CompanyId == company &&
                i.Kind == InvitationKind.Member && i.Status == InvitationStatus.Pending && i.ExpiresAt > now)
                .Select(i => new { i.Id, i.FullName, i.Email, i.Role, i.BranchIds, i.ExpiresAt }).ToListAsync(ct),
            members = members.Where(m => people.ContainsKey(m.UserId)).Select(m => new
            {
                m.UserId, m.Role, m.Status, m.LastAccessAt, m.BranchIds, manageable = Operational.Contains(m.Role), roleName = RoleNames.Spanish(m.Role), m.JobTitle,
                people[m.UserId].FullName, people[m.UserId].Email,
                exceptions = exceptions?.GetValueOrDefault(m.UserId) ?? new Dictionary<string, bool>(),
            }).OrderBy(m => m.FullName),
            roles = Operational.Select(role => new { role, label = RoleNames.Spanish(role), permissions = RolePermissions.Flatten(role) }),
        });
    }

    private static async Task<IResult> ChangeRole(Guid company, Guid member, RoleUpdate input, ISystemDbContext db,
        ICurrentUser actor, TimeProvider clock, CancellationToken ct)
    {
        if (actor.IsSupportSession || actor.UserId is null) return Results.Forbid();
        var reason = input.Reason?.Trim();
        if (!Operational.Contains(input.Role) || !Operational.Contains(input.ExpectedRole) || reason is not { Length: >= 8 and <= 300 })
            return Results.Problem(statusCode: 400, detail: "Elige un rol operativo y escribe un motivo de 8 a 300 caracteres.");
        var context = (DbContext)db;
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        if (!await db.Companies.AnyAsync(c => c.Id == company && c.Status == CompanyStatus.Active, ct))
            return Results.Problem(statusCode: 409, detail: "La empresa debe estar activa.");
        if (input.Role == input.ExpectedRole)
            return Results.Problem(statusCode: 400, detail: "Elige un rol distinto al actual.");
        var changed = await db.Memberships.Where(m => m.CompanyId == company && m.UserId == member &&
            m.Status == MembershipStatus.Active && m.Role == input.ExpectedRole)
            .ExecuteUpdateAsync(update => update.SetProperty(m => m.Role, input.Role), ct);
        if (changed != 1) return Results.Problem(statusCode: 409, detail: "La membresía cambió. Recarga antes de volver a intentarlo.");

        var now = clock.GetUtcNow();
        foreach (var session in await db.Sessions.Where(s => s.UserId == member && s.CompanyId == company && s.RevokedAt == null).ToListAsync(ct))
            session.Revoke(now, "Cambio de rol operativo");
        Record(db, company, actor, now, "member.operational_role_changed",
            $"Cambió el rol de {RoleNames.Spanish(input.ExpectedRole)} a {RoleNames.Spanish(input.Role)}. Motivo: {reason}", member, new AuditDetail
            {
                Object = await PersonAsync(db, member, ct), Reason = reason,
                Changes = [new("Rol", RoleNames.Spanish(input.ExpectedRole), RoleNames.Spanish(input.Role))],
            });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }

    private sealed record InviteInput(string? Name, string? Email, CompanyRole Role, Guid[]? BranchIds);
    private sealed record StatusInput(bool Active, string? Reason);
    private sealed record PasswordInput(string? Password, string? Reason);

    private static async Task<IResult> Invite(Guid company, InviteInput input, ISystemDbContext db, ICurrentUser actor,
        UserManager<AppUser> users, TimeProvider clock, ISecureTokens tokens, IAppLinks links, ITemplateMailer mailer, IInvitationQuotaLock quotaLock, CancellationToken ct)
    {
        if (actor.IsSupportSession || actor.UserId is null) return Results.Forbid();
        var name = input.Name?.Trim();
        var address = input.Email?.Trim().ToLowerInvariant();
        if (name is not { Length: >= 2 and <= 150 } || address is not { Length: <= 254 } ||
            !MailAddress.TryCreate(address, out var parsed) || parsed.Address != address || !Operational.Contains(input.Role))
            return Results.Problem(statusCode: 400, detail: "Ingresa un nombre, un correo válido y un rol operativo.");
        await using var quotaTx = await quotaLock.AcquireAsync(db, company, ct);
        var workspace = await db.Companies.SingleOrDefaultAsync(c => c.Id == company && c.Status == CompanyStatus.Active, ct);
        if (workspace is null) return Results.Problem(statusCode: 409, detail: "La empresa debe estar activa.");
        var branches = await ResolveBranches(db, company, input.BranchIds, ct);
        if (branches is null) return Results.Problem(statusCode: 400, detail: "Selecciona las sucursales de esta empresa.");
        var existing = await users.FindByEmailAsync(address);
        if (existing is not null && await db.Memberships.AnyAsync(m => m.CompanyId == company && m.UserId == existing.Id, ct))
            return Results.Problem(statusCode: 409, detail: "Esta persona ya pertenece a la empresa. Gestiona su acceso desde el listado.");

        var now = clock.GetUtcNow();
        var pending = await db.Invitations.Where(i => i.CompanyId == company && i.Kind == InvitationKind.Member &&
            i.Email == address && i.Status == InvitationStatus.Pending).ToListAsync(ct);
        var quota = await InvitationQuota.Read(db, workspace, now, ct);
        if (quota.Reserve(workspace, pending.Any(i => i.EffectiveStatus(now) == InvitationStatus.Pending) ? 0 : 1, now) is { } full)
            return Results.Problem(statusCode: 409, detail: full.Message);
        foreach (var old in pending) old.Revoke(now);
        var (token, hash) = tokens.Generate();
        var invitation = Invitation.Create(company, InvitationKind.Member, address, name, input.Role, branches, hash, now, actor.UserId, null,
            await mailer.LifetimeAsync(EmailTemplates.Member, ct));
        db.Invitations.Add(invitation);
        Record(db, company, actor, now, "member.platform_invited", $"Invitó a {address} como {RoleNames.Spanish(input.Role)}.", invitation.Id,
            new AuditDetail { Object = address, Changes = [new("Rol", null, RoleNames.Spanish(input.Role))] }, AuditCategory.Administrative);
        await db.SaveChangesAsync(ct);
        await quotaTx.CommitAsync(ct);
        var branchNames = await db.Branches.Where(b => b.CompanyId == company && branches.Contains(b.Id)).Select(b => b.Name).ToListAsync(ct);
        await mailer.SendAsync(InvitationEmail.Member(workspace, invitation, token, links, InvitationEmail.Developer, branchNames)
            with { PropagateFailure = true }, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> SetStatus(Guid company, Guid member, StatusInput input, ISystemDbContext db,
        ICurrentUser actor, TimeProvider clock, IInvitationQuotaLock quotaLock, CancellationToken ct)
    {
        if (actor.IsSupportSession || actor.UserId is null) return Results.Forbid();
        var reason = input.Reason?.Trim();
        if (reason is not { Length: >= 8 and <= 300 }) return Results.Problem(statusCode: 400, detail: "Escribe un motivo de 8 a 300 caracteres.");
        await using var tx = await quotaLock.AcquireAsync(db, company, ct);
        if (input.Active)
        {
            var workspace = await db.Companies.SingleOrDefaultAsync(c => c.Id == company, ct);
            if (workspace is null) return Results.NotFound();
            var quota = await InvitationQuota.Read(db, workspace, clock.GetUtcNow(), ct);
            if (quota.Reserve(workspace, 1, clock.GetUtcNow()) is { } full) return Results.Problem(statusCode: 409, detail: full.Message);
        }
        var status = input.Active ? MembershipStatus.Active : MembershipStatus.Inactive;
        var changed = await db.Memberships.Where(m => m.CompanyId == company && m.UserId == member && m.Status != status &&
            Operational.Contains(m.Role)).ExecuteUpdateAsync(update => update.SetProperty(m => m.Status, status), ct);
        if (changed != 1) return Results.Problem(statusCode: 409, detail: "El acceso ya cambió o no se puede gestionar desde aquí.");
        var now = clock.GetUtcNow();
        foreach (var session in await db.Sessions.Where(s => s.CompanyId == company && s.UserId == member && s.RevokedAt == null).ToListAsync(ct))
            session.Revoke(now, "Cambio de acceso a la empresa");
        Record(db, company, actor, now, "member.platform_access_changed", $"{(input.Active ? "Restauró" : "Retiró")} acceso. Motivo: {reason}", member,
            new AuditDetail
            {
                Object = await PersonAsync(db, member, ct), Reason = reason,
                Changes = [new("Acceso", input.Active ? "Inactivo" : "Activo", input.Active ? "Activo" : "Inactivo")],
            });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> PasswordAccounts(Guid company, ISystemDbContext db, UserManager<AppUser> users,
        ICurrentUser actor, CancellationToken ct)
    {
        if (actor.IsSupportSession) return Results.Forbid();
        if (!await db.Companies.AnyAsync(c => c.Id == company, ct)) return Results.NotFound();
        var members = db.Memberships.AsNoTracking().Where(m => m.CompanyId == company && m.Status == MembershipStatus.Active &&
            Operational.Contains(m.Role) && db.Memberships.Count(other => other.UserId == m.UserId && other.Status == MembershipStatus.Active) == 1);
        var accounts = await members.Join(users.Users.Where(u => !u.IsPlatformAdmin), member => member.UserId, user => user.Id,
            (member, user) => new { member.UserId, member.Role, member.JobTitle, member.LastAccessAt, user.FullName, user.Email })
            .OrderBy(account => account.FullName).ToListAsync(ct);
        return Results.Ok(accounts.Select(account => new { account.UserId, account.FullName, account.Email, account.JobTitle,
            account.LastAccessAt, roleName = RoleNames.Spanish(account.Role) }));
    }

    private static async Task<IResult> ResetPassword(Guid company, Guid member, PasswordInput input, ISystemDbContext db,
        UserManager<AppUser> users, ICurrentUser actor, TimeProvider clock, CancellationToken ct)
    {
        if (actor.IsSupportSession || actor.UserId is null) return Results.Forbid();
        var reason = input.Reason?.Trim();
        if (input.Password is not { Length: >= 8 and <= 128 } || reason is not { Length: >= 8 and <= 300 })
            return Results.Problem(statusCode: 400, detail: "Ingresa una contraseña de 8 a 128 caracteres y un motivo de 8 a 300 caracteres.");
        var memberships = await db.Memberships.Where(m => m.UserId == member && m.Status == MembershipStatus.Active)
            .Select(m => new { m.CompanyId, m.Role }).ToListAsync(ct);
        var target = await users.FindByIdAsync(member.ToString());
        if (target is null || target.IsPlatformAdmin || memberships.Count != 1 || memberships[0].CompanyId != company ||
            !Operational.Contains(memberships[0].Role))
            return Results.Problem(statusCode: 409, detail: "La contraseña solo se puede cambiar desde aquí para colaboradores activos de una sola empresa.");
        await using var tx = await ((DbContext)db).Database.BeginTransactionAsync(ct);
        var token = await users.GeneratePasswordResetTokenAsync(target);
        var result = await users.ResetPasswordAsync(target, token, input.Password);
        if (!result.Succeeded)
            return Results.Problem(statusCode: 400, detail: string.Join(" ", result.Errors.Select(e => e.Description)));
        var now = clock.GetUtcNow();
        foreach (var session in await db.Sessions.Where(s => s.UserId == member && s.RevokedAt == null).ToListAsync(ct))
            session.Revoke(now, "Restablecimiento administrativo de contraseña");
        Record(db, company, actor, now, "member.platform_password_reset", $"Restableció la contraseña. Motivo: {reason}", member,
            new AuditDetail { Object = target.FullName, Reason = reason });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }


    private sealed record AssignmentInput(string? JobTitle, Guid[]? BranchIds);

    private static async Task<Guid[]?> ResolveBranches(ISystemDbContext db, Guid company, Guid[]? requested, CancellationToken ct)
    {
        var available = await db.Branches.Where(b => b.CompanyId == company).Select(b => b.Id).ToListAsync(ct);
        var selected = requested?.Distinct().ToArray() ?? [];
        return (available.Count == 0 || selected.Length > 0) && selected.All(available.Contains) ? selected : null;
    }

    private static async Task<IResult> Assign(Guid company, Guid member, AssignmentInput input, ISystemDbContext db,
        ICurrentUser actor, TimeProvider clock, CancellationToken ct)
    {
        if (actor.IsSupportSession || actor.UserId is null) return Results.Forbid();
        if (input.JobTitle?.Trim().Length > 100) return Results.Problem(statusCode: 400, detail: "El cargo admite hasta 100 caracteres.");
        var branches = await ResolveBranches(db, company, input.BranchIds, ct);
        if (branches is null) return Results.Problem(statusCode: 400, detail: "Selecciona las sucursales de esta empresa.");
        var membership = await db.Memberships.SingleOrDefaultAsync(m => m.CompanyId == company && m.UserId == member &&
            Operational.Contains(m.Role), ct);
        if (membership is null) return Results.NotFound();
        var previousTitle = membership.JobTitle;
        membership.Assign(branches, membership.SupervisorUserId, input.JobTitle);
        var now = clock.GetUtcNow();
        foreach (var session in await db.Sessions.Where(s => s.UserId == member && s.CompanyId == company && s.RevokedAt == null).ToListAsync(ct))
            session.Revoke(now, "Cambio de asignación");
        Record(db, company, actor, now, "member.platform_assignment_changed", "Actualizó el cargo y las sucursales del colaborador.", member,
            new AuditDetail
            {
                Object = await PersonAsync(db, member, ct),
                Changes = previousTitle == membership.JobTitle ? [] : [new("Cargo", previousTitle, membership.JobTitle)],
            }, AuditCategory.DataChange);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
    private sealed record QuotaInput(int? Limit);

    private static async Task<IResult> SetQuota(Guid company, QuotaInput input, ISystemDbContext db,
        ICurrentUser actor, TimeProvider clock, IInvitationQuotaLock quotaLock, CancellationToken ct)
    {
        if (actor.IsSupportSession || actor.UserId is null) return Results.Forbid();
        if (input.Limit is < 1 or > 100000)
            return Results.Problem(statusCode: 400, detail: "El cupo debe ser un número entre 1 y 100000.");
        await using var transaction = await quotaLock.AcquireAsync(db, company, ct);
        var workspace = await db.Companies.SingleOrDefaultAsync(c => c.Id == company, ct);
        if (workspace is null) return Results.NotFound();
        var now = clock.GetUtcNow();
        var quota = await InvitationQuota.Read(db, workspace, now, ct);
        if (input.Limit < quota.ActiveUsers + quota.PendingInvitations)
            return Results.Problem(statusCode: 409, detail: "El límite no puede ser menor que los usuarios activos más las invitaciones vigentes.");
        workspace.SetTechnicalPreferences(workspace.ReadTechnicalPreferences() with { InvitationUserLimit = input.Limit });
        var limit = workspace.EffectiveUserLimit();
        if (limit is null || quota.Used <= limit) workspace.Subscription?.ClearGrace();
        Record(db, company, actor, now, "company.invitation_quota_changed",
            $"Cambió el cupo de {quota.Limit?.ToString() ?? "sin límite"} a {limit?.ToString() ?? "sin límite"}{(input.Limit is null ? " (el del plan)" : "")}.", company,
            new AuditDetail
            {
                Object = workspace.Name, Changes = [new("Cupo de usuarios", quota.Limit?.ToString() ?? "Sin límite", limit?.ToString() ?? "Sin límite")],
            }, AuditCategory.DataChange);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(await InvitationQuota.Read(db, workspace, now, ct));
    }

    private sealed record PermissionsInput(Dictionary<string, bool>? Exceptions, string? Reason);

    private static async Task<IResult> SetPermissions(Guid company, Guid member, PermissionsInput input, ISystemDbContext db,
        ICurrentUser actor, TimeProvider clock, IInvitationQuotaLock quotaLock, CancellationToken ct)
    {
        if (actor.IsSupportSession || actor.UserId is null) return Results.Forbid();
        var reason = input.Reason?.Trim();
        if (reason is not { Length: >= 8 and <= 300 } || input.Exceptions is null ||
            input.Exceptions.Keys.Any(key => !RolePermissions.EditableExceptions.Contains(key)))
            return Results.Problem(statusCode: 400, detail: "Revisa las excepciones e indica un motivo de 8 a 300 caracteres.");
        await using var tx = await quotaLock.AcquireAsync(db, company, ct);
        var workspace = await db.Companies.SingleOrDefaultAsync(c => c.Id == company && c.Status == CompanyStatus.Active, ct);
        var membership = await db.Memberships.AsNoTracking().SingleOrDefaultAsync(m => m.CompanyId == company && m.UserId == member &&
            m.Status == MembershipStatus.Active && Operational.Contains(m.Role), ct);
        if (workspace is null || membership is null) return Results.NotFound();
        var settings = workspace.ReadTechnicalPreferences();
        var all = settings.MemberPermissionOverrides ?? new Dictionary<Guid, Dictionary<string, bool>>();
        var previous = all.GetValueOrDefault(member) ?? new Dictionary<string, bool>();
        if (input.Exceptions.Count == 0) all.Remove(member);
        else all[member] = input.Exceptions;
        workspace.SetTechnicalPreferences(settings with { MemberPermissionOverrides = all });
        var now = clock.GetUtcNow();
        foreach (var session in await db.Sessions.Where(s => s.CompanyId == company && s.UserId == member && s.RevokedAt == null).ToListAsync(ct))
            session.Revoke(now, "Cambio de permisos individuales");
        static string Rule(Dictionary<string, bool> rules, string key) => rules.TryGetValue(key, out var value) ? value ? "Permitir" : "Denegar" : "Heredar";
        var changed = previous.Keys.Union(input.Exceptions.Keys).Where(key => Rule(previous, key) != Rule(input.Exceptions, key))
            .Select(key => new AuditChange(key, Rule(previous, key), Rule(input.Exceptions, key))).ToList();
        var changes = string.Join(", ", changed.Select(c => $"{c.Field} = {c.After!.ToLowerInvariant()}"));
        Record(db, company, actor, now, "member.permission_exceptions_changed", $"Permisos individuales: {changes}. Motivo: {reason}", member,
            new AuditDetail { Object = await PersonAsync(db, member, ct), Reason = reason, Changes = changed });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private sealed record ModulesInput(Module[]? Enabled, Module[]? Previous, string? Reason);

    private static async Task<IResult> SetModules(Guid company, ModulesInput input, ISystemDbContext db,
        ICurrentUser actor, TimeProvider clock, ICompanyModuleCache cache, IInvitationQuotaLock companyLock, CancellationToken ct)
    {
        if (actor.IsSupportSession || actor.UserId is null) return Results.Forbid();
        var reason = input.Reason?.Trim();
        if (reason is not { Length: >= 8 and <= 300 } || input.Enabled is null || input.Previous is null ||
            input.Enabled.Concat(input.Previous).Any(m => !Enum.IsDefined(m)))
            return Results.Problem(statusCode: 400, detail: "Selecciona los módulos e indica un motivo de 8 a 300 caracteres.");
        var enabled = input.Enabled.ToHashSet();
        enabled.UnionWith(Company.CoreModules);
        await using var tx = await companyLock.AcquireAsync(db, company, ct);
        var workspace = await db.Companies.SingleOrDefaultAsync(c => c.Id == company, ct);
        if (workspace is null) return Results.NotFound();
        if (workspace.Status == CompanyStatus.Archived) return Results.Conflict();
        if (workspace.InPlan(Module.Inventory) && !enabled.Contains(Module.Inventory) && enabled.Overlaps([Module.Sales, Module.CustomerOrders, Module.Purchases]))
            return Results.Problem(statusCode: 400, detail: "Compras, pedidos y ventas necesitan el módulo de Inventario.");
        if (enabled.Any(m => !workspace.InPlan(m)))
            return Results.Problem(statusCode: 409, detail: $"El plan {workspace.Plan?.Name} no incluye todos esos módulos. Cambia el plan primero.");
        var previous = Enum.GetValues<Module>().Where(workspace.UsesModule).ToHashSet();
        if (!previous.SetEquals(input.Previous))
            return Results.Problem(statusCode: 409, detail: "Otro administrador cambió los módulos. Recarga la empresa.");
        if (previous.SetEquals(enabled)) return Results.NoContent();
        workspace.SetModules(enabled);
        var now = clock.GetUtcNow();
        foreach (var session in await db.Sessions.Where(s => s.CompanyId == company && s.RevokedAt == null).ToListAsync(ct))
            session.Revoke(now, "Cambio de módulos de la empresa");
        var changes = ModuleCatalog.All.Where(m => previous.Contains(m.Module) != enabled.Contains(m.Module))
            .Select(m => $"{m.Label}: {(enabled.Contains(m.Module) ? "activado" : "desactivado")}");
        Record(db, company, actor, now, "company.modules_changed", $"{string.Join(", ", changes)}. Motivo: {reason}", company, new AuditDetail
        {
            Object = workspace.Name, Reason = reason,
            Changes = [.. ModuleCatalog.All.Where(m => previous.Contains(m.Module) != enabled.Contains(m.Module))
                .Select(m => new AuditChange(m.Label, previous.Contains(m.Module) ? "Activado" : "Desactivado", enabled.Contains(m.Module) ? "Activado" : "Desactivado"))],
        }, AuditCategory.DataChange);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        cache.Forget(company);
        return Results.NoContent();
    }

    private sealed record ArchiveInput(bool Archived, string? Reason, string? Confirmation);

    private static async Task<IResult> SetArchive(Guid company, ArchiveInput input, ISystemDbContext db,
        ICurrentUser actor, TimeProvider clock, IInvitationQuotaLock companyLock, ICompanyModuleCache cache, CancellationToken ct)
    {
        if (actor.IsSupportSession || actor.UserId is null) return Results.Forbid();
        var reason = input.Reason?.Trim();
        if (reason is not { Length: >= 8 and <= 300 }) return Results.Problem(statusCode: 400, detail: "Escribe un motivo de 8 a 300 caracteres.");
        await using var tx = await companyLock.AcquireAsync(db, company, ct);
        var workspace = await db.Companies.SingleOrDefaultAsync(c => c.Id == company, ct);
        if (workspace is null) return Results.NotFound();
        if (input.Archived == (workspace.Status == CompanyStatus.Archived)) return Results.Conflict();
        if (input.Archived && input.Confirmation?.Trim() != workspace.Slug)
            return Results.Problem(statusCode: 400, detail: "Escribe el identificador de la empresa para confirmar.");
        var now = clock.GetUtcNow();
        var previousStatus = CompanyLabels.Status(workspace.Status);
        if (input.Archived)
        {
            workspace.Archive(reason);
            foreach (var invitation in await db.Invitations.Where(i => i.CompanyId == company && i.Status == InvitationStatus.Pending).ToListAsync(ct))
                invitation.Revoke(now);
            foreach (var session in await db.Sessions.Where(s => s.CompanyId == company && s.RevokedAt == null).ToListAsync(ct))
                session.Revoke(now, "Empresa archivada");
        }
        else workspace.RestoreArchive();
        Record(db, company, actor, now, input.Archived ? "company.archived" : "company.archive_restored", reason, company, new AuditDetail
        {
            Object = workspace.Name, Reason = reason, Changes = [new("Estado", previousStatus, CompanyLabels.Status(workspace.Status))],
        }, input.Archived ? AuditCategory.Suspension : AuditCategory.Reactivation);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        cache.Forget(company);
        return Results.NoContent();
    }

    private static void Record(ISystemDbContext db, Guid company, ICurrentUser actor, DateTimeOffset now, string action, string description, Guid target,
        AuditDetail detail, AuditCategory category = AuditCategory.Security) =>
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, category, company, now, actor.UserId, actor.Name,
            action, description, "TeamAccess", target.ToString(), detail: detail));

    private static async Task<string> PersonAsync(ISystemDbContext db, Guid user, CancellationToken ct) =>
        await ((DbContext)db).Set<AppUser>().Where(u => u.Id == user).Select(u => u.FullName).FirstOrDefaultAsync(ct) ?? "un colaborador";
}
