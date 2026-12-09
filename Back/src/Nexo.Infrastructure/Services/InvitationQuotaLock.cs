using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nexo.Application.Common;
using Nexo.Application.Team;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Infrastructure.Services;

internal sealed class InvitationQuotaLock : IInvitationQuotaLock
{
    public async Task<IDbContextTransaction> AcquireAsync(IAppDbContext context, Guid company, CancellationToken ct)
    {
        var db = (NexoDbContext)context;
        var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var key = "nexo.team.quota:" + company.ToString("N");
            await db.Database.ExecuteSqlInterpolatedAsync($"select pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}