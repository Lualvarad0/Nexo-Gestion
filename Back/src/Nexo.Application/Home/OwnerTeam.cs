using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Identity;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Service;
using Nexo.Domain.Visits;

namespace Nexo.Application.Home;

public sealed record OwnerTeamQuery(Guid? BranchId);
public sealed record OwnerTeamMember(Guid Id, string Name, string Role, string Initials, int? Deliveries,
    int? Sales, int VisitsToday, int OpenOrders, int Capacity);

internal sealed class OwnerTeamHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, IUserDirectory people, TimeProvider clock)
    : IHandler<OwnerTeamQuery, IReadOnlyList<OwnerTeamMember>>
{
    private const int DefaultCapacity = 12;

    public async Task<Result<IReadOnlyList<OwnerTeamMember>>> Handle(OwnerTeamQuery query, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } company) return Guard.NoCompany;
        if (!user.HasPermission(Module.Team, PermissionAction.View))
            return Error.Forbidden("inicio.equipo", "No tienes permiso para ver el equipo.");
        if (!await OwnerHomeData.HasBranch(db, company, query.BranchId, ct)) return OwnerHomeData.InvalidBranch;

        var zoneId = await db.Companies.Where(c => c.Id == company).Select(c => c.TimeZone).SingleAsync(ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var now = clock.GetUtcNow();
        var local = TimeZoneInfo.ConvertTime(now, zone).DateTime;
        var today = DateOnly.FromDateTime(local);
        var monday = OwnerHomeData.Utc(local.Date.AddDays(-(((int)local.DayOfWeek + 6) % 7)), zone);
        var members = await db.Memberships.AsNoTracking().Where(m => m.CompanyId == company && m.Status == MembershipStatus.Active)
            .ToListAsync(ct);
        if (query.BranchId is { } branch) members = members.Where(m => m.BranchIds.Contains(branch)).ToList();
        var names = await people.GetAsync(members.Select(m => m.UserId), ct);
        var orders = OwnerHomeData.Orders(db, company, query.BranchId);
        var workloads = await orders.Where(o => o.Status != ServiceOrderStatus.Delivered)
            .GroupBy(o => o.TechnicianUserId).Select(g => new { Id = g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Total, ct);
        var deliveries = await orders.Where(o => o.DeliveredAt >= monday && o.DeliveredAt <= now)
            .GroupBy(o => o.TechnicianUserId).Select(g => new { Id = g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Total, ct);
        var sales = await OwnerHomeData.Sales(db, company, query.BranchId).Where(s => s.SoldAt >= monday && s.SoldAt <= now)
            .GroupBy(s => s.SoldByUserId).Select(g => new { Id = g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Total, ct);
        var visits = await db.Visits.Where(v => v.CompanyId == company && v.Date == today && v.Status != VisitStatus.Cancelled)
            .GroupBy(v => v.AssignedUserId).Select(g => new { Id = g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Total, ct);

        return Result.Success<IReadOnlyList<OwnerTeamMember>>([.. members.Where(m => names.ContainsKey(m.UserId)).Select(m =>
        {
            var name = names[m.UserId].FullName;
            return new OwnerTeamMember(m.UserId, name, RoleNames.Spanish(m.Role),
                string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(part => char.ToUpperInvariant(part[0]))),
                m.Role is CompanyRole.Technician or CompanyRole.FieldStaff ? deliveries.GetValueOrDefault(m.UserId) : null,
                m.Role == CompanyRole.Sales ? sales.GetValueOrDefault(m.UserId) : null,
                visits.GetValueOrDefault(m.UserId), workloads.GetValueOrDefault(m.UserId), DefaultCapacity);
        }).OrderByDescending(m => m.OpenOrders).ThenBy(m => m.Name)]);
    }
}
