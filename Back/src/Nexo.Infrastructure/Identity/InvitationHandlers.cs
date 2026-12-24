using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexo.Application.Common;
using Nexo.Application.Emails;
using Nexo.Application.Identity;
using Nexo.Application.Team;
using Nexo.Domain.Common;
using Nexo.Domain.Customers;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Infrastructure.Identity;

/// <summary>Abre el enlace del correo: dice si sirve y, solo si sirve, muestra los datos de la invitación.</summary>
internal sealed class OpenActivationHandler(ISystemDbContext db, ISecureTokens tokens, UserManager<AppUser> users, IUserDirectory directory,
    IAppLinks links, TimeProvider clock) : IHandler<OpenActivationQuery, ActivationView>
{
    public async Task<Result<ActivationView>> Handle(OpenActivationQuery q, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var invitation = await InvitationLookup.FindAsync(db, tokens, q.Token, ct);
        var company = invitation is null ? null : await db.Companies.FirstAsync(c => c.Id == invitation.CompanyId, ct);
        var state = invitation?.EffectiveStatus(now) switch
        {
            InvitationStatus.Accepted => ActivationState.Used,
            InvitationStatus.Expired => ActivationState.Expired,
            InvitationStatus.Revoked => ActivationState.Replaced,
            InvitationStatus.Pending when company!.Status is CompanyStatus.Active or CompanyStatus.Pending => ActivationState.Valid,
            _ => ActivationState.Invalid,
        };
        if (state != ActivationState.Valid) return new ActivationView(state, links.SupportEmail, null);

        if (invitation!.MarkOpened(now))
        {
            db.AuditLogs.Add(AuditLog.Create(AuditScope.Company, AuditCategory.Security, company!.Id, now, null, invitation.FullName, "invitation.opened",
                $"{invitation.FullName} abrió el enlace de invitación.", "Invitation", invitation.Id.ToString(),
                detail: new AuditDetail { Object = company.Name }));
            await db.SaveChangesAsync(ct);
        }
        var (first, last) = InvitationNames.Split(invitation);
        return new ActivationView(state, links.SupportEmail, new ActivationInvitation(company!.Name, company.LogoInitials, company.LogoBackground,
            invitation.Email, first, last, RoleNames.Spanish(invitation.Role), invitation.Role == CompanyRole.CompanyOwner,
            await users.FindByEmailAsync(invitation.Email) is not null, await InvitationNames.InviterAsync(invitation, directory, ct),
            invitation.ExpiresAt, invitation.Message));
    }
}

public static class InvitationNames
{
    public static (string First, string Last) Split(Invitation invitation)
    {
        // Invitar solo con el correo deja como nombre la parte anterior a la arroba: mejor que la persona lo escriba.
        if (string.Equals(invitation.FullName, invitation.Email.Split('@')[0], StringComparison.OrdinalIgnoreCase)) return ("", "");
        var parts = invitation.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var names = parts.Length >= 4 ? parts.Length - 2 : 1;
        return (string.Join(' ', parts.Take(names)), string.Join(' ', parts.Skip(names)));
    }

    public static async Task<string> InviterAsync(Invitation invitation, IUserDirectory directory, CancellationToken ct)
    {
        if (invitation.Kind == InvitationKind.Owner || invitation.InvitedByUserId is not { } id) return InvitationEmail.Developer;
        return (await directory.GetAsync([id], ct)).TryGetValue(id, out var person) ? person.FullName : InvitationEmail.Developer;
    }
}

internal static class InvitationLookup
{
    public static Error Invalid => Error.NotFound("invitation.invalid", "El enlace de invitación no es válido.");

    public static Task<Invitation?> FindAsync(ISystemDbContext db, ISecureTokens tokens, string token, CancellationToken ct)
    {
        var hash = tokens.Hash(token.Trim());
        return db.Invitations.FirstOrDefaultAsync(i => i.TokenHash == hash || i.ReminderHashes.Contains(hash), ct);
    }

    public static Error? StateError(Invitation invitation, DateTimeOffset now) => invitation.EffectiveStatus(now) switch
    {
        InvitationStatus.Accepted => Error.Conflict("invitation.already_accepted", "Esta invitación ya fue aceptada. Ingresa con tu correo."),
        InvitationStatus.Revoked => Error.Conflict("invitation.revoked", "Esta invitación fue revocada. Pide una nueva al administrador."),
        InvitationStatus.Expired => Error.Conflict("invitation.expired", "Esta invitación venció. Pide una nueva al administrador."),
        _ => null,
    };
}

/// <summary>
/// «Pedir un enlace nuevo»: marca la invitación para que salga en «Requiere tu atención» del superadministrador y avisa por
/// correo a quien invitó. Nunca se le dice al visitante si la invitación existe.
/// </summary>
internal sealed partial class ActivationLinkRequests(IServiceScopeFactory scopes, ILogger<ActivationLinkRequests> logger) : IActivationLinkRequests
{
    public void Queue(RequestActivationLinkCommand request) => _ = Task.Run(async () =>
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await RecordAsync(scope.ServiceProvider, request, CancellationToken.None);
        }
        catch (Exception ex)
        {
            LogFailed(ex);
        }
    });

    private static async Task RecordAsync(IServiceProvider services, RequestActivationLinkCommand request, CancellationToken ct)
    {
        var db = services.GetRequiredService<ISystemDbContext>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var invitation = string.IsNullOrWhiteSpace(request.Token) ? null
            : await InvitationLookup.FindAsync(db, services.GetRequiredService<ISecureTokens>(), request.Token, ct);
        if (invitation is null && !string.IsNullOrWhiteSpace(request.Email))
        {
            var address = request.Email.Trim().ToLowerInvariant();
            invitation = await db.Invitations.Where(i => i.Email == address).OrderByDescending(i => i.SentAt).FirstOrDefaultAsync(ct);
        }
        if (invitation is null || !invitation.RequestLink(now)) return;

        var company = await db.Companies.FirstAsync(c => c.Id == invitation.CompanyId, ct);
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Company, AuditCategory.Security, company.Id, now, null, invitation.FullName, "invitation.link_requested",
            $"{invitation.FullName} pidió un enlace nuevo para activar su cuenta.", "Invitation", invitation.Id.ToString(),
            detail: new AuditDetail { Object = company.Name }));
        await db.SaveChangesAsync(ct);

        var users = services.GetRequiredService<UserManager<AppUser>>();
        var inviter = invitation.InvitedByUserId is { } id ? await users.FindByIdAsync(id.ToString()) : null;
        List<AppUser> recipients = inviter is { IsDisabled: false } ? [inviter]
            : [.. (await users.Users.Where(u => u.IsPlatformAdmin).ToListAsync(ct)).Where(u => !u.IsDisabled)];
        var links = services.GetRequiredService<IAppLinks>();
        var owner = invitation.Kind == InvitationKind.Owner;
        foreach (var recipient in recipients)
            await services.GetRequiredService<IEmailSender>().SendAsync(new EmailMessage(recipient.Email!, $"{invitation.FullName} pide un enlace nuevo para {company.Name}",
                "Piden un enlace de activación nuevo",
                [$"{invitation.FullName} ({invitation.Email}) no pudo activar su cuenta de {company.Name} con el enlace que tenía.", "Reenvía la invitación para que reciba uno nuevo."])
            {
                Greeting = $"Hola, {recipient.FullName}:",
                ActionText = "Revisar la invitación",
                ActionUrl = links.Page(recipient.IsPlatformAdmin ? $"/plataforma/empresas/{company.Id}" : "/app/equipo/invitaciones"),
                Details = [new("Empresa", company.Name), new("Rol", RoleNames.Spanish(invitation.Role)), new("Tipo", owner ? "Propietario" : "Colaborador")],
            }, ct);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "No se pudo registrar la solicitud de un enlace de activación")]
    private partial void LogFailed(Exception ex);
}

internal sealed class AcceptInvitationHandler(
    ISystemDbContext db, ISecureTokens tokens, UserManager<AppUser> users, SessionIssuer sessions, TimeProvider clock, IInvitationQuotaLock quotaLock,
    ITemplateMailer mailer, IAppLinks links)
    : IHandler<AcceptInvitationCommand, AuthResult>
{
    public async Task<Result<AuthResult>> Handle(AcceptInvitationCommand c, CancellationToken ct)
    {
        var companyId = (await InvitationLookup.FindAsync(db, tokens, c.Token, ct))?.CompanyId;
        if (companyId is null) return InvitationLookup.Invalid;
        await using var quotaTx = await quotaLock.AcquireAsync(db, companyId.Value, ct);
        var now = clock.GetUtcNow();
        var invitation = await InvitationLookup.FindAsync(db, tokens, c.Token, ct);
        if (invitation is null) return InvitationLookup.Invalid;
        // Se leyó antes de tener el bloqueo: otra petición pudo aceptarla o revocarla mientras tanto.
        await ((NexoDbContext)db).Entry(invitation).ReloadAsync(ct);
        if (InvitationLookup.StateError(invitation, now) is { } stateError) return stateError;
        var company = await db.Companies.FirstAsync(x => x.Id == invitation.CompanyId, ct);
        if (company.Status is not (CompanyStatus.Active or CompanyStatus.Pending))
            return Error.Forbidden("company.suspended", $"El espacio de {company.Name} no está activo.");
        if (company is { Status: CompanyStatus.Pending, Subscription: null })
            return Error.Conflict("company.without_plan", $"{company.Name} todavía no tiene un plan. Escríbenos a soporte para activarla.");

        var user = await users.FindByEmailAsync(invitation.Email);
        if (user is null)
        {
            if (c.Account is not { } account) return Error.Validation("invitation.account", "Completa tus datos para crear la cuenta.");
            user = AppUser.Create(invitation.Email, $"{account.FirstName.Trim()} {account.LastName.Trim()}", now);
            user.PhoneNumber = Customer.NormalizeMobile(account.Phone);
            user.TermsAcceptedAt = now;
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
            membership = CompanyMembership.Create(invitation.CompanyId, user.Id, invitation.Role, invitation.BranchIds);
            db.Memberships.Add(membership);
        }
        else
        {
            membership.ChangeRole(invitation.Role);
            membership.Reactivate();
        }
        if (invitation.Role != CompanyRole.CompanyOwner) membership.StartFirstSteps(now);

        var starts = invitation.Kind == InvitationKind.Owner && company.Status == CompanyStatus.Pending;
        if (starts)
        {
            company.Activate(DateRules.Today(clock));
            ((NexoDbContext)db).CompanyOnboardings.Add(CompanyOnboarding.Start(company.Id, now));
        }
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Company, AuditCategory.Security, company.Id, now, user.Id, user.FullName,
            "invitation.accepted", $"{user.FullName} aceptó la invitación como {RoleNames.Spanish(invitation.Role)}.", "Invitation",
            invitation.Id.ToString(), detail: new AuditDetail { Object = company.Name, Changes = [new("Rol", null, RoleNames.Spanish(invitation.Role))] }));
        await db.SaveChangesAsync(ct);
        await quotaTx.CommitAsync(ct);

        if (company.Status != CompanyStatus.Active)
            return Error.Forbidden("company.suspended", $"El espacio de {company.Name} no está activo.");
        if (starts)
            await mailer.SendAsync(CompanyEmail.Create(EmailTemplates.Welcome, company, invitation.Email, user.FullName, links.Page("/app/inicio"), null, ("rol", "Propietario")), ct);
        return await sessions.StartAsync(user, company.Id, null, c.Client, ct);
    }
}
