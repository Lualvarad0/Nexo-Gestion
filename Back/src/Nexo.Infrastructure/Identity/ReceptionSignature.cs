using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Service;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Infrastructure.Identity;

internal sealed class ReceptionSignature(ISystemDbContext db, ICurrentUser current) : IReceptionSignature
{
    private const string PngPrefix = "data:image/png;base64,";

    public async Task<byte[]?> GetForCurrentUser(CancellationToken ct)
    {
        if (current.UserId is not { } id || current.IsSupportSession) return null;
        var png = await ((NexoDbContext)db).Users.AsNoTracking().Where(user => user.Id == id)
            .Select(user => user.ProfileSignature).SingleOrDefaultAsync(ct);
        return png?.StartsWith(PngPrefix, StringComparison.Ordinal) == true
            ? Convert.FromBase64String(png[PngPrefix.Length..]) : null;
    }
}
