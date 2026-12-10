using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;
using Nexo.Domain.Support;

namespace Nexo.Application.Platform;

public sealed record GetPlatformSummaryQuery(string Period);
public sealed record PlatformSummary(int ActiveCompanies, int NewCompaniesThisMonth, int CompaniesUsedThisWeek,
    int PendingCompanies, int ExpiredInvitations, int OpenTickets, int TicketsWithoutResponse24Hours,
    int ActiveUsers, int RegisteredUsers, int OrdersCreated);

internal sealed class GetPlatformSummaryHandler(ISystemDbContext db, TimeProvider clock)
    : IHandler<GetPlatformSummaryQuery, PlatformSummary>
{
    public async Task<Result<PlatformSummary>> Handle(GetPlatformSummaryQuery query, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var periodDays = query.Period switch { "1d" => 1, "30d" => 30, _ => 7 };
        var periodStart = now.AddDays(-periodDays);
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var weekStart = now.AddDays(-7);
        var companies = db.Companies.Where(company =>
            !company.Slug.StartsWith("ws-prueba-e2e") &&
            !company.Slug.StartsWith("ws-ferreteria-e2e") &&
            !company.Name.ToLower().Contains("e2e"));
        var ids = await companies.Select(company => company.Id).ToListAsync(ct);
        var memberships = db.Memberships.Where(membership => ids.Contains(membership.CompanyId) && membership.Status == MembershipStatus.Active);
        var activeUsers = await memberships.Where(membership => membership.LastAccessAt >= periodStart)
            .Select(membership => membership.UserId).Distinct().CountAsync(ct);
        var registeredUsers = await memberships.Select(membership => membership.UserId).Distinct().CountAsync(ct);
        var usedCompanies = await memberships.Where(membership => membership.LastAccessAt >= weekStart)
            .Select(membership => membership.CompanyId).Distinct().CountAsync(ct);
        var openTickets = db.Tickets.Where(ticket => ids.Contains(ticket.CompanyId) &&
            ticket.Estado != EstadoTicket.Resuelto && ticket.Estado != EstadoTicket.Cerrado);
        var staleTickets = await openTickets.CountAsync(ticket => ticket.UltimoUsuarioEn <= now.AddHours(-24)
            && (ticket.UltimoSoporteEn == null || ticket.UltimoSoporteEn < ticket.UltimoUsuarioEn), ct);
        var openTicketCount = await openTickets.CountAsync(ct);
        var orders = await db.ServiceOrders.CountAsync(order => ids.Contains(order.CompanyId) && order.ReceivedAt >= periodStart, ct);
        var active = await companies.CountAsync(company => company.Status == CompanyStatus.Active, ct);
        var pending = await companies.CountAsync(company => company.Status == CompanyStatus.Pending, ct);
        var newCompanies = await companies.CountAsync(company => company.CreatedAt >= monthStart, ct);
        var expired = await db.Invitations.CountAsync(invitation => ids.Contains(invitation.CompanyId)
            && invitation.Kind == InvitationKind.Owner && invitation.Status == InvitationStatus.Pending
            && invitation.ExpiresAt <= now, ct);

        return new PlatformSummary(active, newCompanies, usedCompanies, pending, expired, openTicketCount,
            staleTickets, activeUsers, registeredUsers, orders);
    }
}
