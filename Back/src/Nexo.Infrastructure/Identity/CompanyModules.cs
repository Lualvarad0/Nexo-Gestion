using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nexo.Application.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;

namespace Nexo.Infrastructure.Identity;

/// <summary>
/// Módulos que usa cada empresa: los que incluye su plan y no apagó en Configuración → Módulos. Se guarda en memoria 30 segundos:
/// un cambio se aplica a las peticiones en ese plazo y al menú en la siguiente renovación de la sesión.
/// </summary>
public sealed class CompanyModules(IServiceScopeFactory scopes, IMemoryCache cache) : ICompanyModuleCache
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    private sealed record Access(HashSet<Module> Modules, HashSet<PlanModule> Features);

    public async Task<bool> UsesAsync(Guid companyId, Module module, CancellationToken ct) =>
        Company.CoreModules.Contains(module) || (await ReadAsync(companyId, ct)).Modules.Contains(module);

    public async Task<bool> IncludesAsync(Guid companyId, PlanModule feature, CancellationToken ct) => (await ReadAsync(companyId, ct)).Features.Contains(feature);

    private async Task<Access> ReadAsync(Guid companyId, CancellationToken ct) => (await cache.GetOrCreateAsync(Key(companyId), async entry =>
    {
        entry.AbsoluteExpirationRelativeToNow = Lifetime;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ISystemDbContext>();
        var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == companyId, ct);
        return new Access([.. Enum.GetValues<Module>().Where(m => company?.UsesModule(m) ?? true)],
            [.. Enum.GetValues<PlanModule>().Where(f => company?.Plan?.Includes(f) ?? true)]);
    }))!;

    public void Forget(Guid companyId) => cache.Remove(Key(companyId));

    private static string Key(Guid companyId) => $"company-modules:{companyId}";
}
