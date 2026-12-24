using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;

namespace Nexo.Application.Team;

public interface IInvitationQuotaLock
{
    Task<IDbContextTransaction> AcquireAsync(IAppDbContext context, Guid company, CancellationToken ct);
}

/// <summary>
/// Cupo de personas de una empresa: el que se le fijó a mano o el de su plan. Al pasarlo empieza la gracia, que permite
/// <paramref name="Extra"/> personas más hasta <paramref name="GraceEndsAt"/>. Después no deja sumar a nadie, pero nadie pierde acceso.
/// </summary>
public sealed record InvitationQuota(int ActiveUsers, int PendingInvitations, int? Limit, int Extra = 0, DateTimeOffset? GraceEndsAt = null,
    LimitState State = LimitState.Ok)
{
    public int Used => ActiveUsers + PendingInvitations;
    /// <summary>Cuántas personas más se pueden sumar ahora, con la gracia incluida.</summary>
    public int? Remaining => Limit.HasValue ? Math.Max(0, Limit.Value + Extra - Used) : null;
    public static Error Full => Error.Conflict("team.invitation_quota", "No quedan cupos suficientes en el plan de la empresa. Hay que ampliar el plan para sumar a más personas.");
    public bool Allows(int additional) => additional <= 0 || Remaining is null || additional <= Remaining;

    /// <summary>Aparta los cupos. Si con ellos se pasa el límite, empieza a contar la gracia.</summary>
    public Error? Reserve(Company company, int additional, DateTimeOffset now)
    {
        if (!Allows(additional)) return Full;
        if (additional > 0 && Used + additional > Limit) company.Subscription?.StartGrace(now);
        return null;
    }

    public static async Task<InvitationQuota> Read(IAppDbContext db, Company company, DateTimeOffset now, CancellationToken ct)
    {
        var active = await db.Memberships.CountAsync(m => m.CompanyId == company.Id && m.Status == MembershipStatus.Active, ct);
        var pending = await db.Invitations.CountAsync(i => i.CompanyId == company.Id && i.Status == InvitationStatus.Pending && i.ExpiresAt > now, ct);
        var settings = await db.PlatformSettings.AsNoTracking().SingleAsync(ct);
        var ends = PlanLimits.GraceEnds(company, settings);
        return new(active, pending, company.EffectiveUserLimit(), ends is null || ends > now ? settings.GraceUsers : 0, ends,
            PlanLimits.State(company, active + pending, settings, now));
    }
}
