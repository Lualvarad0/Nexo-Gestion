using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Common;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Infrastructure.Services;

/// <summary>Recorre la cadena de huellas de la auditoría. Corre cada día a las 03:00 y cuando se pulsa «Verificar ahora».</summary>
public sealed class AuditIntegrity(ISystemDbContext systemDb, ICurrentUser user, TimeProvider clock, ILogger<AuditIntegrity> logger) : IAuditIntegrity
{
    public const string Id = "platform-audit-integrity";
    private readonly NexoDbContext _db = (NexoDbContext)systemDb;

    [DisableConcurrentExecution(300)]
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var check = await VerifyAsync(cancellationToken);
        if (check.Intact) await PurgeAsync(check, cancellationToken);
    }

    public async Task<AuditCheck> VerifyAsync(CancellationToken cancellationToken)
    {
        var anchor = await _db.AuditChecks.AsNoTracking().OrderByDescending(x => x.Id).FirstOrDefaultAsync(cancellationToken);
        var result = await _db.Database.SqlQuery<Verification>(
            $"SELECT total, head_seq, head_hash, problem, broken_id FROM audit_verify()")
            .SingleAsync(cancellationToken);
        var automatic = user.UserId is null;
        var name = automatic ? "Sistema" : user.Name;
        // Si la cadena está rota se conserva el último extremo bueno: la siguiente verificación debe volver a fallar.
        var headSeq = result.Problem is null ? result.HeadSeq : anchor?.HeadSeq ?? 0;
        var headHash = result.Problem is null ? result.HeadHash : anchor?.HeadHash ?? AuditCheck.Genesis;
        var check = AuditCheck.Create(clock.GetUtcNow(), user.UserId, name, automatic, result.Total, anchor?.AnchorSeq ?? 0,
            anchor?.AnchorHash ?? AuditCheck.Genesis, headSeq, headHash, 0, result.Problem, result.BrokenId);
        _db.AuditChecks.Add(check);
        _db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.System, null, check.CheckedAt, user.UserId, name, "audit.verified",
            check.Intact ? $"Verificó la integridad del registro: {check.Total} registros, cadena intacta."
                : $"Verificó la integridad del registro y encontró una alteración: {check.Problem}",
            "AuditCheck", detail: new AuditDetail
            {
                Object = "integridad del registro", Automatic = automatic, Sensitive = !check.Intact,
                Result = check.Intact ? AuditLog.Ok : "Cadena alterada",
            }));
        await _db.SaveChangesAsync(cancellationToken);
        if (!check.Intact)
            logger.LogError("La auditoría fue alterada: {Problem} (registro {AuditId}).", check.Problem, check.BrokenAuditId);
        return check;
    }

    /// <summary>Quita el tramo inicial con más de dos años y guarda la última huella borrada como nuevo comienzo de la cadena.</summary>
    private async Task PurgeAsync(AuditCheck check, CancellationToken ct)
    {
        var cutoff = clock.GetUtcNow() - AuditCheck.Retention;
        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        var firstKept = await _db.AuditSeals.Where(s => s.SealedAt >= cutoff || _db.AuditLogs.Any(a => a.Id == s.AuditId && a.OccurredAt >= cutoff))
            .MinAsync(s => (long?)s.Seq, ct);
        var last = await _db.AuditSeals.AsNoTracking().Where(s => s.Seq < firstKept).OrderByDescending(s => s.Seq).FirstOrDefaultAsync(ct);
        if (last is null) return;
        await _db.AuditLogs.Where(a => _db.AuditSeals.Any(s => s.AuditId == a.Id && s.Seq <= last.Seq)).ExecuteDeleteAsync(ct);
        var purged = await _db.AuditSeals.Where(s => s.Seq <= last.Seq).ExecuteDeleteAsync(ct);
        _db.AuditChecks.Add(AuditCheck.Create(clock.GetUtcNow(), null, "Sistema", true, check.Total - purged, last.Seq, last.Hash,
            check.HeadSeq, check.HeadHash, purged, null, null));
        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Se quitaron {Purged} registros de auditoría con más de dos años.", purged);
    }

    private sealed record Verification(long Total, long HeadSeq, string HeadHash, string? Problem, Guid? BrokenId);
}
