using Microsoft.EntityFrameworkCore;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;

namespace Nexo.Infrastructure.Seeding;

public sealed partial class DevSeeder
{
    private const string CrossRoleEmail = "roles.inicio@nexogestion.test";

    private async Task SeedCrossRoleHomeAsync(CancellationToken ct)
    {
        var companies = await _db.Companies.Where(c => c.Status == CompanyStatus.Active &&
            (c.Slug == "ws-tecnosur" || c.Slug == "ws-climatec")).ToListAsync(ct);
        if (companies.Count != 2) return;

        var account = _users[CrossRoleEmail] = await userManager.FindByEmailAsync(CrossRoleEmail) ?? await UserAsync(CrossRoleEmail, "Nexo Prueba de Inicio");
        var companyIds = companies.Select(c => c.Id).ToArray();
        var exists = await _db.Memberships.Where(m => m.UserId == account.Id && companyIds.Contains(m.CompanyId))
            .Select(m => m.CompanyId).ToListAsync(ct);
        foreach (var company in companies.Where(c => !exists.Contains(c.Id)))
        {
            var branchIds = await _db.Branches.Where(b => b.CompanyId == company.Id && b.IsActive)
                .Select(b => b.Id).ToListAsync(ct);
            var role = company.Slug == "ws-tecnosur" ? CompanyRole.CompanyOwner : CompanyRole.Technician;
            await AddMemberAsync(company, CrossRoleEmail, account.FullName, role, branchIds, true);
        }
        await _db.SaveChangesAsync(ct);
    }
}
