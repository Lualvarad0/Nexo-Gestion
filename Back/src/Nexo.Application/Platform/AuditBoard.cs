using Nexo.Application.Common;
using Nexo.Domain.Common;

namespace Nexo.Application.Platform;

// Contratos del tablero de auditoría del superadministrador (/api/plataforma/auditoria).

public sealed record AuditFilter(string? Text = null, DateOnly? From = null, DateOnly? To = null, string? Person = null, Guid? CompanyId = null,
    string? Category = null, bool OnlySensitive = false, bool HideAutomatic = false, bool HideTests = false);

/// <summary>Un registro contado como frase: «Persona» + verbo + objeto. Los intentos fallidos seguidos llegan como uno solo.</summary>
public sealed record AuditItem(Guid Id, DateTimeOffset At, string Person, string Verb, string? Object, string Action, string Category,
    Guid? CompanyId, string? CompanyName, string? CompanyInitials, string? CompanyColor, string? Reason, string Result, string? Ip,
    string? Device, bool Sensitive, bool Automatic, int Attempts);

public sealed record AuditPage(IReadOnlyList<AuditItem> Items, string? Next, IReadOnlyDictionary<string, int>? Counts, bool AnyRecord);

public sealed record AuditSealInfo(long Seq, string Hash, string PreviousHash, bool Intact);

public sealed record AuditItemDetail(AuditItem Item, string Description, IReadOnlyList<AuditChange> Changes, DateTimeOffset? FirstAttemptAt, AuditSealInfo? Seal);

public sealed record AuditOption(string Id, string Name);

public sealed record AuditOptions(IReadOnlyList<AuditOption> People, IReadOnlyList<AuditOption> Companies);

public sealed record AuditIndicator(int Value, IReadOnlyList<int> Series);

public sealed record AuditActivity(DateTimeOffset From, int Normal, int Sensitive);

public sealed record AuditPerson(string Name, string? UserId, string Role, DateTimeOffset LastAt, int Count);

public sealed record AuditAddress(string Ip, int Attempts, string? Target, bool Blocked, DateTimeOffset LastAt);

public sealed record AuditDevice(Guid Id, string Person, string Device, DateTimeOffset At);

public sealed record AuditSecurity(int Failed, int BlockedAddresses, int NewDevices, int Accepted, int BlockedAccounts,
    IReadOnlyList<AuditAddress> Addresses, IReadOnlyList<AuditDevice> Devices);

public sealed record AuditSupportSession(Guid Id, Guid CompanyId, string CompanyName, string? CompanyInitials, string? CompanyColor, string Person,
    string Reason, string? Ticket, bool ReadOnly, DateTimeOffset StartedAt, DateTimeOffset ExpiresAt, DateTimeOffset? EndedAt, string State, int Minutes, int ExtendedMinutes);

public sealed record AuditIntegrityInfo(bool? Intact, string? Problem, DateTimeOffset? CheckedAt, long Total, DateTimeOffset? OldestAt, IReadOnlyList<int> Series);

public sealed record AuditSummary(DateTimeOffset Now, int Days, int People, AuditIndicator Actions, AuditIndicator Sensitive, AuditIndicator Support,
    int SupportMinutes, AuditIndicator Failed, IReadOnlyList<AuditActivity> Activity, IReadOnlyDictionary<string, int> Categories,
    IReadOnlyList<AuditPerson> Authors, AuditSecurity Security, IReadOnlyList<AuditSupportSession> Sessions,
    IReadOnlyList<AuditSupportSession> OpenSessions, AuditIntegrityInfo Integrity);

public interface IAuditBoard
{
    Task<Result<AuditPage>> ListAsync(AuditFilter filter, string? cursor, CancellationToken ct);
    Task<Result<AuditItemDetail>> GetAsync(Guid id, CancellationToken ct);
    Task<AuditOptions> OptionsAsync(CancellationToken ct);
    Task<AuditSummary> SummaryAsync(int days, CancellationToken ct);
    /// <summary>Deja constancia de la exportación y devuelve el CSV.</summary>
    Task<Result<byte[]>> ExportAsync(AuditFilter filter, CancellationToken ct);
    Task<AuditIntegrityInfo> IntegrityAsync(CancellationToken ct);
    Task<Result<Done>> CloseSupportAsync(Guid grantId, CancellationToken ct);
}
