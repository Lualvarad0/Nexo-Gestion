using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Support;

namespace Nexo.Infrastructure.Persistence;

public sealed class SupportAgents(ISystemDbContext db) : IAgentesSoporte
{
    public async Task<IReadOnlyList<OpcionSoporte>> ListarAsync(CancellationToken ct) =>
        await ((NexoDbContext)db).Users.Where(u => u.IsPlatformAdmin)
            .OrderBy(u => u.FullName).Select(u => new OpcionSoporte(u.Id, u.FullName)).ToListAsync(ct);
}

