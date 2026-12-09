using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;

namespace Nexo.Application.Team;

public interface IInvitationQuotaLock
{
    Task<IDbContextTransaction> AcquireAsync(IAppDbContext context, Guid company, CancellationToken ct);
}

public sealed record InvitationQuota(int ActiveUsers, int PendingInvitations, int? Limit)
{
    public int? Remaining => Limit.HasValue ? Math.Max(0, Limit.Value - ActiveUsers - PendingInvitations) : null;
    public static Error Full => Error.Conflict("team.invitation_quota", "No quedan cupos suficientes. Contacta al administrador de Nexo Gestión para ampliar el límite.");
    public bool Allows(int additional) => additional <= 0 || Remaining is null || additional <= Remaining;

    public static async Task<InvitationQuota> Read(IAppDbContext db, Company company, DateTimeOffset now, CancellationToken ct)
    {
        var active = await db.Memberships.CountAsync(m => m.CompanyId == company.Id && m.Status == MembershipStatus.Active, ct);
        var pending = await db.Invitations.CountAsync(i => i.CompanyId == company.Id && i.Status == InvitationStatus.Pending && i.ExpiresAt > now, ct);
        return new(active, pending, company.ReadTechnicalPreferences().InvitationUserLimit);
    }
}