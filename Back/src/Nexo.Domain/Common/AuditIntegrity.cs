namespace Nexo.Domain.Common;

/// <summary>Eslabón de la cadena: huella sha256 del registro unida a la del anterior. Lo escribe la base al confirmar cada registro.</summary>
public sealed class AuditSeal
{
    private AuditSeal() { }

    public long Seq { get; private set; }
    public Guid AuditId { get; private set; }
    public string PreviousHash { get; private set; } = "";
    public string Hash { get; private set; } = "";
    public DateTimeOffset SealedAt { get; private set; }
}

/// <summary>
/// Resultado de una verificación de la cadena. También guarda dónde empieza (tras borrar lo de más de dos años) y dónde
/// terminaba, para notar si alguien quita los últimos registros.
/// </summary>
public sealed class AuditCheck
{
    /// <summary>Huella anterior al primer registro de todos.</summary>
    public static readonly string Genesis = new('0', 64);
    public static readonly TimeSpan Retention = TimeSpan.FromDays(731);

    private AuditCheck() { }

    public long Id { get; private set; }
    public DateTimeOffset CheckedAt { get; private set; }
    public Guid? UserId { get; private set; }
    public string UserName { get; private set; } = "";
    public bool Automatic { get; private set; }
    public long Total { get; private set; }
    public long AnchorSeq { get; private set; }
    public string AnchorHash { get; private set; } = Genesis;
    public long HeadSeq { get; private set; }
    public string HeadHash { get; private set; } = Genesis;
    public long Purged { get; private set; }
    public string? Problem { get; private set; }
    public Guid? BrokenAuditId { get; private set; }

    public bool Intact => Problem is null;

    public static AuditCheck Create(DateTimeOffset at, Guid? userId, string userName, bool automatic, long total,
        long anchorSeq, string anchorHash, long headSeq, string headHash, long purged, string? problem, Guid? brokenAuditId) => new()
    {
        CheckedAt = at, UserId = userId, UserName = userName, Automatic = automatic, Total = total, AnchorSeq = anchorSeq,
        AnchorHash = anchorHash, HeadSeq = headSeq, HeadHash = headHash, Purged = purged, Problem = problem, BrokenAuditId = brokenAuditId,
    };
}
