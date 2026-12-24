using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexo.Application.Common;
using Nexo.Domain.Identity;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Infrastructure.Services;

public sealed class AppOptions
{
    public const string Section = "App";

    /// <summary>URL pública de la aplicación web, usada en los enlaces de los correos.</summary>
    public string PublicUrl { get; set; } = "http://localhost:4200";

    /// <summary>Correo de soporte que se muestra a los clientes y recibe las respuestas a las invitaciones.</summary>
    public string SupportEmail { get; set; } = "soporte@nexogestion.app";
}

internal sealed class AppLinks(IOptions<AppOptions> options, Nexo.Application.Platform.IPlatformSettings settings) : IAppLinks
{
    public string Invitation(string token) => Page($"/activar/{Uri.EscapeDataString(token)}");
    public string Page(string path) => options.Value.PublicUrl.TrimEnd('/') + path;
    public string SupportEmail => settings.Read<Nexo.Application.Platform.GeneralSettings>().SupportEmail is { Length: > 0 } saved ? saved : options.Value.SupportEmail;
}

internal sealed class UserDirectory(ISystemDbContext db) : IUserDirectory
{
    public async Task<IReadOnlyDictionary<Guid, UserSummary>> GetAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, UserSummary>();
        return await ((NexoDbContext)db).Users.AsNoTracking().Where(u => ids.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => new UserSummary(u.Id, u.FullName, u.Email ?? "", u.BirthDate), cancellationToken);
    }
}

/// <summary>Trabajo diario de Hangfire: marca como vencidas las invitaciones pendientes fuera de plazo.</summary>
public sealed partial class ExpireInvitationsJob(ISystemDbContext db, TimeProvider clock, ILogger<ExpireInvitationsJob> logger)
{
    public const string Id = "expire-invitations";

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var due = await db.Invitations.Where(i => i.Status == InvitationStatus.Pending && i.ExpiresAt <= now).ToListAsync(cancellationToken);
        var expired = due.Count(i => i.ExpireIfDue(now));
        if (expired > 0) await db.SaveChangesAsync(cancellationToken);
        LogExpired(expired);
        return expired;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Invitaciones vencidas: {Count}")]
    private partial void LogExpired(int count);
}
