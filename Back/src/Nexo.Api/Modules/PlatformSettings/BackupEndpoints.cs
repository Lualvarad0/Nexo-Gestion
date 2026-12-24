using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Api.Modules.PlatformSettings;

internal sealed record LastBackup(DateTimeOffset At, bool Ok, string Text);

internal sealed record LastDownload(DateTimeOffset At, string File);

internal sealed record BackupState(LastBackup? Last, LastDownload? Download, int ReminderDays, bool Overdue);

/// <summary>Respaldos: aviso de que uno se descargó a la PC y lo que se sabe del último.</summary>
internal static partial class BackupEndpoints
{
    public const string RateLimit = "backup-download";

    internal sealed record DownloadedInput(string? Token);

    /// <summary>Lo llama <c>descargar-respaldo.ps1</c>. El token lo crea el servidor, dura 6 horas y sirve una vez.</summary>
    public static void MapBackupNotice(this RouteGroupBuilder api) =>
        api.MapPost("/backups/downloaded", async (DownloadedInput input, ISystemDbContext system, ISecureTokens tokens, TimeProvider clock, CancellationToken ct) =>
        {
            var db = (NexoDbContext)system;
            var now = clock.GetUtcNow();
            if (input.Token is not { } token || !TokenShape().IsMatch(token)) return Rejected();
            var hash = tokens.Hash(token);
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            // Una sola instrucción: dos avisos simultáneos con el mismo token no pueden pasar los dos.
            var used = await db.BackupDownloads.Where(d => d.TokenHash == hash && d.CompletedAt == null && d.ExpiresAt > now)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.CompletedAt, now), ct);
            if (used == 0) return Rejected();
            var file = await db.BackupDownloads.Where(d => d.TokenHash == hash).Select(d => d.FileName).SingleAsync(ct);
            db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.System, null, now, null, "Script de respaldo", "backup.downloaded",
                $"Descargó el respaldo {file} a la PC del administrador.", "Backup", detail: new AuditDetail { Object = $"respaldo {file}", Sensitive = true, Automatic = false }));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.NoContent();
        }).WithTags("Plataforma").AllowAnonymous().RequireRateLimiting(RateLimit);

    public static void MapBackupState(this RouteGroupBuilder settings) =>
        settings.MapGet("/backups", async (ISystemDbContext db, IPlatformSettings store, TimeProvider clock, CancellationToken ct) =>
            Results.Ok(await ReadAsync((NexoDbContext)db, clock.GetUtcNow(), store.Read<RetentionSettings>().ReminderDays, ct)));

    public static async Task<BackupState> ReadAsync(NexoDbContext db, DateTimeOffset now, int reminderDays, CancellationToken ct)
    {
        var last = await db.AuditLogs.AsNoTracking().Where(a => a.Action == "backup.created" || a.Action == "backup.failed")
            .OrderByDescending(a => a.OccurredAt).Select(a => new LastBackup(a.OccurredAt, a.Action == "backup.created", a.Description)).FirstOrDefaultAsync(ct);
        var download = await db.BackupDownloads.AsNoTracking().Where(d => d.CompletedAt != null)
            .OrderByDescending(d => d.CompletedAt).Select(d => new LastDownload(d.CompletedAt!.Value, d.FileName)).FirstOrDefaultAsync(ct);
        return new(last, download, reminderDays, BackupDownload.Overdue(download?.At, now, reminderDays));
    }

    private static IResult Rejected() => Error.NotFound("backup.token_invalid", "El aviso no es válido, venció o ya se usó.").ToProblem();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex TokenShape();
}
