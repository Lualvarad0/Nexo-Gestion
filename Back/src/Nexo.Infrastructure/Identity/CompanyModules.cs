using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nexo.Application.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;

namespace Nexo.Infrastructure.Identity;

/// <summary>
/// Módulos que cada empresa decidió usar (Configuración → Módulos). Se guarda en memoria 30 segundos: un cambio se aplica a las
/// peticiones en ese plazo y al menú en la siguiente renovación de la sesión.
/// </summary>
public sealed class CompanyModules(IServiceScopeFactory scopes, IMemoryCache cache) : ICompanyModuleCache
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    public async Task<bool> UsesAsync(Guid companyId, Module module, CancellationToken ct)
    {
        if (Company.CoreModules.Contains(module)) return true;
        var disabled = await cache.GetOrCreateAsync($"company-modules:{companyId}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = Lifetime;
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ISystemDbContext>();
            var list = await db.Companies.AsNoTracking().Where(c => c.Id == companyId).Select(c => c.DisabledModules).FirstOrDefaultAsync(ct);
            return (list ?? []).ToHashSet();
        });
        return disabled is null || !disabled.Contains(module.ToString());
    }

    public void Forget(Guid companyId) => cache.Remove($"company-modules:{companyId}");
}
