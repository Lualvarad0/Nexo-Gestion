using Nexo.Domain.Common;

namespace Nexo.Application.Platform;

public interface IAuditIntegrity
{
    Task<AuditCheck> VerifyAsync(CancellationToken cancellationToken);
}
