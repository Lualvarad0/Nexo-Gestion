using System.Globalization;
using Hangfire;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Nexo.Application.Common;
using Nexo.Application.Emails;
using Nexo.Application.Identity;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Persistence;
using Npgsql;

namespace Nexo.Infrastructure.Identity;

/// <summary>Vida de los accesos de soporte: abrir, cerrar una sola vez y vencer, siempre con su registro y el aviso al propietario.</summary>
public sealed class SupportSessions(ISystemDbContext systemDb, UserManager<AppUser> users, ITemplateMailer mailer, IAppLinks links,
    TimeProvider clock, IOptionsSnapshot<SupportOptions> options)
{
    public const string Id = "platform-support-expiry";
    private readonly NexoDbContext db = (NexoDbContext)systemDb;

    public Task<SupportAccessGrant?> OpenAsync(Guid userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return db.SupportGrants.AsNoTracking().FirstOrDefaultAsync(g => g.PlatformUserId == userId && g.EndedAt == null && g.ExpiresAt > now, ct);
    }

    /// <summary>Cierra los accesos que llegaron a su hora. Corre cada minuto; quien llega primero deja el único registro.</summary>
    [DisableConcurrentExecution(60)]
    public async Task RunAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        foreach (var grant in await db.SupportGrants.AsNoTracking().Where(g => g.EndedAt == null && g.ExpiresAt <= now).ToListAsync(ct))
            await CloseAsync(grant, grant.ExpiresAt, null, null, null, ct);
    }

    /// <summary>Error que recibe una pestaña cuyo acceso ya terminó. Si venció y nadie lo había cerrado, lo cierra.</summary>
    internal async Task<Error> FinishedAsync(Guid grantId, CancellationToken ct)
    {
        var grant = await db.SupportGrants.AsNoTracking().FirstOrDefaultAsync(g => g.Id == grantId, ct);
        if (grant is null) return Error.Unauthorized("support.expired", "La sesión de soporte terminó");
        if (grant.EndedAt is null && grant.ExpiresAt <= clock.GetUtcNow()) await CloseAsync(grant, grant.ExpiresAt, null, null, null, ct);
        var company = await db.Companies.Where(c => c.Id == grant.CompanyId).Select(c => c.Name).FirstOrDefaultAsync(ct);
        return Error.Unauthorized("support.expired", $"La sesión de soporte en {company ?? "la empresa"} terminó");
    }

    /// <returns>Falso si otra petición ya lo había cerrado.</returns>
    internal Task<bool> EndAsync(SupportAccessGrant grant, Guid userId, string? userName, string? note, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return now >= grant.ExpiresAt ? CloseAsync(grant, grant.ExpiresAt, null, null, null, ct) : CloseAsync(grant, now, userId, userName, note, ct);
    }

    /// <summary>Sin <paramref name="userId"/> el cierre es por vencimiento.</summary>
    private async Task<bool> CloseAsync(SupportAccessGrant grant, DateTimeOffset at, Guid? userId, string? userName, string? note, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var expired = userId is null;
        var person = userName ?? await db.Users.Where(u => u.Id == (userId ?? grant.PlatformUserId)).Select(u => u.FullName).FirstOrDefaultAsync(ct) ?? "Superadministrador";
        var company = await db.Companies.AsNoTracking().FirstAsync(c => c.Id == grant.CompanyId, ct);
        var length = Length(at - grant.StartedAt);
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            // La condición sobre ExpiresAt evita vencer un acceso que se acaba de ampliar en otra pestaña.
            var closed = await db.SupportGrants.Where(g => g.Id == grant.Id && g.EndedAt == null && (!expired || g.ExpiresAt == grant.ExpiresAt))
                .ExecuteUpdateAsync(g => g.SetProperty(x => x.EndedAt, at), ct);
            if (closed == 0) return false;
            await db.Sessions.Where(s => s.SupportGrantId == grant.Id && s.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now).SetProperty(x => x.RevokedReason, expired ? "support_expired" : "support_ended"), ct);
            db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.SupportAccess, grant.CompanyId, now, userId ?? grant.PlatformUserId, person,
                expired ? "support.expired" : "support.ended",
                (expired ? "Venció el" : "Finalizó") + $" acceso como {Mode(grant)} a {company.Slug} ({length})", "SupportAccessGrant", grant.Id.ToString(),
                detail: new AuditDetail
                {
                    Object = company.Name, Reason = ReasonOf(grant), Result = expired ? "Vencido" : "Cerrado", Automatic = expired,
                    Changes = [new("Duración", null, length), .. note is null ? Array.Empty<AuditChange>() : [new AuditChange("Cierre", null, note)]],
                }));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        await NotifyOwnerAsync(EmailTemplates.SupportEnded, grant, company, person, length, new("Cierre", expired ? "Llegó a su hora" : "Lo cerró soporte"), ct);
        return true;
    }

    /// <summary>Guarda el acceso y su registro. Un índice único impide que el mismo superadministrador tenga dos abiertos.</summary>
    internal async Task<Result<SupportAccessGrant>> StartAsync(SupportAccessGrant grant, Company company, AppUser user, CancellationToken ct)
    {
        await RunAsync(ct);
        if (await OpenAsync(user.Id, ct) is not null) return AlreadyOpen;
        var length = Length(grant.ExpiresAt - grant.StartedAt);
        db.SupportGrants.Add(grant);
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.SupportAccess, company.Id, grant.StartedAt, user.Id, user.FullName,
            "support.started", $"Acceso como {Mode(grant)} a {company.Slug} ({length}, solo lectura) · Motivo: {ReasonOf(grant)}", "SupportAccessGrant", grant.Id.ToString(),
            detail: new AuditDetail
            {
                Object = company.Name, Reason = ReasonOf(grant), Result = "Abierto",
                Changes = [new("Duración", null, length), new("Acceso", null, $"{Mode(grant)}, solo lectura"), new("Vence", null, Hour(grant.ExpiresAt))],
            }));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return AlreadyOpen;
        }
        await NotifyOwnerAsync(EmailTemplates.Support, grant, company, user.FullName, length, new("Acceso", $"{Mode(grant)}, solo lectura"), ct);
        return grant;
    }

    private static Error AlreadyOpen => Error.Conflict("support.already_open", "Ya tienes una sesión de soporte abierta. Vuelve a ella o ciérrala antes de entrar a otra empresa.");

    private async Task NotifyOwnerAsync(string template, SupportAccessGrant grant, Company company, string person, string length, EmailDetail extra, CancellationToken ct)
    {
        if (!options.Value.NotifyOwner) return;
        var owner = await OwnerAsync(company.Id, ct);
        await mailer.SendAsync(CompanyEmail.Create(template, company, owner?.Email ?? company.ContactEmail, owner?.FullName ?? company.ContactName,
            links.Page("/app/soporte"), [new("Motivo", grant.Reason), new("Duración", length), extra, new("Ticket", grant.Ticket ?? "—")],
            ("invita", person), ("acceso", "solo lectura"), ("motivo", grant.Reason)), ct);
    }

    internal async Task<AppUser?> OwnerAsync(Guid companyId, CancellationToken ct)
    {
        var id = await db.Memberships.IgnoreQueryFilters().Where(m => m.CompanyId == companyId && m.Role == CompanyRole.CompanyOwner && m.Status == MembershipStatus.Active)
            .OrderBy(m => m.CreatedAt).Select(m => (Guid?)m.UserId).FirstOrDefaultAsync(ct);
        return id is { } owner ? await users.FindByIdAsync(owner.ToString()) : null;
    }

    internal async Task<SupportActivity> ActivityAsync(SupportAccessGrant grant, CancellationToken ct)
    {
        var company = await db.Companies.Where(c => c.Id == grant.CompanyId).Select(c => c.Name).FirstAsync(ct);
        var changes = await db.AuditLogs.CountAsync(a => a.CompanyId == grant.CompanyId && a.UserId == grant.PlatformUserId && a.Scope == AuditScope.Company &&
            a.OccurredAt >= grant.StartedAt, ct);
        return new SupportActivity(grant.Id, company, grant.Reason, grant.Ticket, grant.StartedAt, grant.ExpiresAt, grant.Reads, changes);
    }

    /// <summary>Suma una consulta sin cargar la fila: varias peticiones llegan a la vez.</summary>
    public Task CountReadAsync(Guid grantId, CancellationToken ct) =>
        db.SupportGrants.Where(g => g.Id == grantId).ExecuteUpdateAsync(g => g.SetProperty(x => x.Reads, x => x.Reads + 1), ct);

    private static string Mode(SupportAccessGrant grant) => grant.AsOwner ? "Propietario" : "Soporte";

    internal static string ReasonOf(SupportAccessGrant grant) => grant.Reason + (grant.Ticket is null ? "" : $" · Ticket {grant.Ticket}");

    internal static string Hour(DateTimeOffset at) => at.ToOffset(TimeSpan.FromHours(-5)).ToString("HH:mm", CultureInfo.InvariantCulture);

    internal static string Length(TimeSpan time)
    {
        var minutes = Math.Max(1, (int)Math.Round(time.TotalMinutes));
        return minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";
    }
}

internal sealed class StartSupportAccessHandler(ISystemDbContext db, ICurrentUser current, UserManager<AppUser> users, SessionIssuer sessions,
    SupportSessions support, IOptionsSnapshot<SupportOptions> options, TimeProvider clock) : IHandler<StartSupportAccessCommand, AuthResult>
{
    public async Task<Result<AuthResult>> Handle(StartSupportAccessCommand c, CancellationToken ct)
    {
        var user = current.UserId is { } id ? await users.FindByIdAsync(id.ToString()) : null;
        if (user is null || !user.IsPlatformAdmin || current.IsSupportSession)
            return Error.Forbidden("platform.forbidden", "Solo la administración de la plataforma puede solicitar acceso de soporte.");
        var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync(x => x.Id == c.CompanyId, ct);
        if (company is null) return Error.NotFound("company.not_found", "No encontramos la empresa.");
        if (company.Status == CompanyStatus.Archived) return Error.Conflict("company.archived", "Primero restaura la empresa.");
        if (company.Status == CompanyStatus.Pending)
            return Error.Conflict("company.pending", "El espacio aún no tiene datos: está pendiente de activación.");
        if (c.AsOwner && (company.Status != CompanyStatus.Active || await support.OwnerAsync(company.Id, ct) is null))
            return Error.Conflict("support.owner_unavailable", "La empresa debe tener un propietario activo para usar este acceso.");

        var grant = SupportAccessGrant.Start(company.Id, user.Id, c.Reason, c.Ticket, TimeSpan.FromMinutes(options.Value.DurationMinutes), clock.GetUtcNow(), c.AsOwner);
        if (grant.IsFailure) return grant.Error!;
        var started = await support.StartAsync(grant.Value, company, user, ct);
        if (started.IsFailure) return started.Error!;
        // La sesión de Plataforma sigue viva: la de soporte es otra, con su propio token.
        return await sessions.StartAsync(user, company.Id, started.Value, c.Client, ct);
    }
}

internal sealed class ResumeSupportAccessHandler(ICurrentUser current, UserManager<AppUser> users, SessionIssuer sessions, SupportSessions support)
    : IHandler<ResumeSupportAccessCommand, AuthResult>
{
    public async Task<Result<AuthResult>> Handle(ResumeSupportAccessCommand c, CancellationToken ct)
    {
        var user = current.UserId is { } id ? await users.FindByIdAsync(id.ToString()) : null;
        if (user is null || !user.IsPlatformAdmin || current.IsSupportSession)
            return Error.Forbidden("platform.forbidden", "Solo la administración de la plataforma puede solicitar acceso de soporte.");
        if (await support.OpenAsync(user.Id, ct) is not { } grant) return Error.Conflict("support.none", "No hay un acceso de soporte abierto.");
        return await sessions.StartAsync(user, grant.CompanyId, grant, c.Client, ct);
    }
}

internal sealed class OpenSupportHandler(TimeProvider clock, ICurrentUser current, SupportSessions support, IOptionsSnapshot<SupportOptions> options)
    : IHandler<OpenSupportQuery, SupportStatus>
{
    public async Task<Result<SupportStatus>> Handle(OpenSupportQuery q, CancellationToken ct) => new SupportStatus(
        current.UserId is { } id && await support.OpenAsync(id, ct) is { } grant ? await support.ActivityAsync(grant, ct) : null, options.Value.DurationMinutes, clock.GetUtcNow());
}

internal sealed class EndSupportAccessHandler(ICurrentUser current, SupportSessions support) : IHandler<EndSupportAccessCommand, Done>
{
    public async Task<Result<Done>> Handle(EndSupportAccessCommand c, CancellationToken ct)
    {
        if (current.UserId is not { } id || !current.IsSupportSession || await support.OpenAsync(id, ct) is not { } grant)
            return Error.Conflict("support.none", "No hay un acceso de soporte activo.");
        await support.EndAsync(grant, id, current.Name, null, ct);
        return new Done();
    }
}

internal sealed class ExtendSupportAccessHandler(ISystemDbContext db, ICurrentUser current, UserManager<AppUser> users, SessionIssuer sessions, ISecureTokens tokens,
    IOptionsSnapshot<SupportOptions> options, TimeProvider clock) : IHandler<ExtendSupportAccessCommand, AuthResult>
{
    public async Task<Result<AuthResult>> Handle(ExtendSupportAccessCommand c, CancellationToken ct)
    {
        if (current.SessionId is not { } sid) return AuthErrors.NoSession;
        var session = await db.Sessions.FirstOrDefaultAsync(s => s.Id == sid, ct);
        if (session?.SupportGrantId is not { } grantId) return Error.Conflict("support.none", "No hay un acceso de soporte activo.");
        var user = await users.FindByIdAsync(session.UserId.ToString());
        if (user is null) return AuthErrors.SessionExpired;

        var now = clock.GetUtcNow();
        var minutes = options.Value.ExtensionMinutes;
        var grant = await db.SupportGrants.FirstAsync(g => g.Id == grantId, ct);
        var before = grant.ExpiresAt;
        var extended = grant.Extend(TimeSpan.FromMinutes(minutes), TimeSpan.FromMinutes(options.Value.MaximumMinutes), now);
        if (extended.IsFailure) return extended.Error!;
        foreach (var open in await db.Sessions.Where(s => s.SupportGrantId == grantId && s.RevokedAt == null).ToListAsync(ct)) open.ExtendUntil(grant.ExpiresAt);
        var (refresh, hash) = tokens.Generate();
        session.Rotate(hash, now);
        var company = await db.Companies.Where(x => x.Id == grant.CompanyId).Select(x => new { x.Slug, x.Name }).FirstAsync(ct);
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.SupportAccess, grant.CompanyId, now, user.Id, user.FullName,
            "support.extended", $"Amplió {minutes} min el acceso a {company.Slug}", "SupportAccessGrant", grant.Id.ToString(),
            detail: new AuditDetail
            {
                Object = company.Name, Reason = SupportSessions.ReasonOf(grant), Result = $"Ampliado {minutes} min",
                Changes = [new("Vence", SupportSessions.Hour(before), SupportSessions.Hour(grant.ExpiresAt)),
                    new("Duración", SupportSessions.Length(before - grant.StartedAt), SupportSessions.Length(grant.ExpiresAt - grant.StartedAt))],
            }));
        await db.SaveChangesAsync(ct);
        return await sessions.ContinueAsync(user, session, refresh, ct);
    }
}
