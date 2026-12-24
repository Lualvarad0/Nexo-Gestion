using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexo.Application.Common;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Infrastructure.Services;

/// <summary>
/// Pasa a S3 las fotos y archivos que están en la base: los recién subidos y los de antes de activar S3.
/// La copia de la base se quita solo cuando S3 confirmó la suya, así que se puede interrumpir y repetir sin perder nada.
/// </summary>
public sealed class MoveFilesJob(ISystemDbContext systemDb, IFileStore store, TimeProvider clock, ILogger<MoveFilesJob> logger)
{
    public const string Id = "files.move";
    private const int Batch = 100;
    // Corre cada minuto: se detiene antes para no encimarse con la siguiente vuelta.
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(50);
    private readonly NexoDbContext _db = (NexoDbContext)systemDb;

    public async Task RunAsync(CancellationToken ct)
    {
        if (!store.Enabled) return;
        var until = clock.GetUtcNow() + Budget;
        try
        {
            var moved = await IntakeImages(until, ct) + await VisitFiles(until, ct) + await TicketFiles(until, ct)
                + await ProductPhotos(until, ct) + await ProfilePhotos(until, ct);
            if (moved > 0) logger.LogInformation("S3: {Count} archivos pasaron de la base al almacén.", moved);
        }
        catch (FileStoreException)
        {
            // El motivo ya está en los registros y en Estado del sistema. Las fotos siguen en la base y se reintenta al minuto.
        }
    }

    /// <summary>Archivos que siguen en la base.</summary>
    public static async Task<int> PendingAsync(NexoDbContext db, CancellationToken ct) =>
        await db.ServiceIntakeImages.IgnoreQueryFilters().CountAsync(x => x.Content != null, ct) +
        await db.Set<Domain.Visits.VisitAttachment>().IgnoreQueryFilters().CountAsync(x => x.Content != null, ct) +
        await db.TicketAdjuntos.IgnoreQueryFilters().CountAsync(x => x.Contenido != null, ct) +
        await db.Products.IgnoreQueryFilters().CountAsync(x => x.Photo != null, ct) +
        await db.Users.CountAsync(x => x.ProfilePhoto != null, ct);

    private Task<int> IntakeImages(DateTimeOffset until, CancellationToken ct)
    {
        var rows = _db.ServiceIntakeImages.IgnoreQueryFilters().AsNoTracking().Where(x => x.Content != null);
        return Each(rows.OrderBy(x => x.Id).Select(x => x.Id), until, async id =>
        {
            var file = await rows.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (file is null) return;
            var key = $"empresas/{file.CompanyId}/ordenes/{file.OrderId}/{id}";
            await store.WriteAsync(key, file.Content!, file.Mime, ct);
            await _db.ServiceIntakeImages.IgnoreQueryFilters().Where(x => x.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.StorageKey, key).SetProperty(x => x.Content, (byte[]?)null), ct);
        }, ct);
    }

    private Task<int> VisitFiles(DateTimeOffset until, CancellationToken ct)
    {
        var all = _db.Set<Domain.Visits.VisitAttachment>().IgnoreQueryFilters();
        var rows = all.AsNoTracking().Where(x => x.Content != null);
        return Each(rows.OrderBy(x => x.Id).Select(x => x.Id), until, async id =>
        {
            var file = await rows.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (file is null) return;
            var key = $"empresas/{file.CompanyId}/visitas/{id}";
            await store.WriteAsync(key, file.Content!, file.Mime ?? "application/octet-stream", ct);
            await all.Where(x => x.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.StorageKey, key).SetProperty(x => x.Content, (byte[]?)null), ct);
        }, ct);
    }

    private Task<int> TicketFiles(DateTimeOffset until, CancellationToken ct)
    {
        var rows = _db.TicketAdjuntos.IgnoreQueryFilters().AsNoTracking().Where(x => x.Contenido != null);
        return Each(rows.OrderBy(x => x.Id).Select(x => x.Id), until, async id =>
        {
            var file = await rows.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (file is null) return;
            var key = $"empresas/{file.CompanyId}/soporte/{id}";
            await store.WriteAsync(key, file.Contenido!, file.TipoMime, ct);
            await _db.TicketAdjuntos.IgnoreQueryFilters().Where(x => x.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.StorageKey, key).SetProperty(x => x.Contenido, (byte[]?)null), ct);
        }, ct);
    }

    private Task<int> ProductPhotos(DateTimeOffset until, CancellationToken ct)
    {
        var rows = _db.Products.IgnoreQueryFilters().Where(x => x.Photo != null);
        return Each(rows.OrderBy(x => x.Id).Select(x => x.Id), until, async id =>
        {
            var row = await rows.Where(x => x.Id == id).Select(x => new { x.CompanyId, x.Photo, x.PhotoKey }).SingleOrDefaultAsync(ct);
            if (row is null) return;
            await Replace(row.Photo!, row.PhotoKey, $"empresas/{row.CompanyId}/productos/{id}/{Guid.NewGuid():N}",
                // Si alguien la cambió mientras subía, no coincide y la nueva pasa en la próxima vuelta.
                key => rows.Where(x => x.Id == id && x.Photo == row.Photo)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.PhotoKey, key).SetProperty(x => x.Photo, (string?)null), ct), ct);
        }, ct);
    }

    private Task<int> ProfilePhotos(DateTimeOffset until, CancellationToken ct)
    {
        var rows = _db.Users.Where(x => x.ProfilePhoto != null);
        return Each(rows.OrderBy(x => x.Id).Select(x => x.Id), until, async id =>
        {
            var row = await rows.Where(x => x.Id == id).Select(x => new { x.ProfilePhoto, x.ProfilePhotoKey }).SingleOrDefaultAsync(ct);
            if (row is null) return;
            await Replace(row.ProfilePhoto!, row.ProfilePhotoKey, $"usuarios/{id}/{Guid.NewGuid():N}",
                key => rows.Where(x => x.Id == id && x.ProfilePhoto == row.ProfilePhoto)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ProfilePhotoKey, key).SetProperty(x => x.ProfilePhoto, (string?)null), ct), ct);
        }, ct);
    }

    private async Task Replace(string photo, string? previous, string key, Func<string, Task<int>> save, CancellationToken ct)
    {
        await store.WriteAsync(key, Convert.FromBase64String(photo[(photo.IndexOf(',') + 1)..]), "image/jpeg", ct);
        await store.DeleteAsync(await save(key) == 1 ? previous : key);
    }

    /// <summary>De a un archivo, para no cargar en memoria todas las fotos a la vez.</summary>
    private async Task<int> Each(IQueryable<Guid> pending, DateTimeOffset until, Func<Guid, Task> move, CancellationToken ct)
    {
        var count = 0;
        while (clock.GetUtcNow() < until)
        {
            var ids = await pending.Take(Batch).ToListAsync(ct);
            foreach (var id in ids)
            {
                if (clock.GetUtcNow() >= until) return count;
                await move(id);
                count++;
            }
            if (ids.Count < Batch) break;
        }
        return count;
    }
}
