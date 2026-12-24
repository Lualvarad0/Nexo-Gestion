using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexo.Application.Common;

namespace Nexo.Infrastructure.Services;

public sealed class FileStoreOptions
{
    public const string Section = "Files";
    /// <summary>Vacío: las fotos se quedan en la base.</summary>
    public string Bucket { get; set; } = "";
    public string Region { get; set; } = "us-east-1";
    /// <summary>Solo para otro servicio compatible con S3 o para pruebas. Vacío: Amazon.</summary>
    public string ServiceUrl { get; set; } = "";
}

/// <summary>Las credenciales no se configuran aquí: en AWS las da el rol de IAM del servidor.</summary>
internal sealed class S3FileStore(IOptions<FileStoreOptions> options, IMemoryCache cache, ILogger<S3FileStore> logger) : IFileStore, IDisposable
{
    private readonly FileStoreOptions _options = options.Value;
    private AmazonS3Client? _client;
    private readonly Lock _gate = new();

    public bool Enabled => !string.IsNullOrWhiteSpace(_options.Bucket);

    private AmazonS3Client Client
    {
        get
        {
            if (!Enabled) throw new FileStoreException("El almacén de fotos no está configurado (Files:Bucket).");
            lock (_gate)
            {
                if (_client is not null) return _client;
                var config = new AmazonS3Config { Timeout = TimeSpan.FromSeconds(20), MaxErrorRetry = 2 };
                if (string.IsNullOrWhiteSpace(_options.ServiceUrl))
                    config.RegionEndpoint = RegionEndpoint.GetBySystemName(string.IsNullOrWhiteSpace(_options.Region) ? "us-east-1" : _options.Region);
                else (config.ServiceURL, config.ForcePathStyle) = (_options.ServiceUrl, true);
                return _client = new AmazonS3Client(config);
            }
        }
    }

    public Task WriteAsync(string key, byte[] content, string mime, CancellationToken ct) => Run("guardar", key, async () =>
    {
        using var body = new MemoryStream(content, writable: false);
        await Client.PutObjectAsync(new PutObjectRequest { BucketName = _options.Bucket, Key = key, InputStream = body, ContentType = mime }, ct);
        return true;
    });

    public Task<byte[]> ReadAsync(string key, CancellationToken ct) => Run("leer", key, async () =>
    {
        using var response = await Client.GetObjectAsync(_options.Bucket, key, ct);
        using var buffer = new MemoryStream();
        await response.ResponseStream.CopyToAsync(buffer, ct);
        return buffer.ToArray();
    });

    public async Task<string?> PhotoAsync(string? pending, string? key, CancellationToken ct)
    {
        if (pending is not null || key is null) return pending;
        // Cada foto nueva estrena clave, así que lo guardado en memoria nunca queda viejo.
        if (cache.TryGetValue(CacheKey(key), out string? cached)) return cached;
        try
        {
            var photo = "data:image/jpeg;base64," + Convert.ToBase64String(await ReadAsync(key, ct));
            // Solo las de perfil: se piden en cada renovación de sesión y pesan poco.
            if (key.StartsWith("usuarios/", StringComparison.Ordinal))
                cache.Set(CacheKey(key), photo, new MemoryCacheEntryOptions { SlidingExpiration = TimeSpan.FromHours(1) });
            return photo;
        }
        catch (FileStoreException) { return null; }
    }

    public async Task DeleteAsync(string? key)
    {
        if (key is null) return;
        cache.Remove(CacheKey(key));
        try { await Run("borrar", key, () => Client.DeleteObjectAsync(_options.Bucket, key, CancellationToken.None)); }
        catch (FileStoreException) { /* Ya quedó en los registros. */ }
    }

    public async Task DeleteCompanyAsync(Guid company)
    {
        if (!Enabled) return;
        var prefix = $"empresas/{company}/";
        try
        {
            await Run("borrar", prefix, async () =>
            {
                while (true)
                {
                    var page = await Client.ListObjectsV2Async(new ListObjectsV2Request { BucketName = _options.Bucket, Prefix = prefix });
                    if (page.S3Objects is not { Count: > 0 } found) return true;
                    foreach (var item in found) await Client.DeleteObjectAsync(_options.Bucket, item.Key);
                }
            });
        }
        catch (FileStoreException) { /* Ya quedó en los registros. */ }
    }

    public Task CheckAsync(CancellationToken ct) => Run("consultar", _options.Bucket, () =>
        Client.ListObjectsV2Async(new ListObjectsV2Request { BucketName = _options.Bucket, MaxKeys = 1 }, ct));

    private async Task<T> Run<T>(string action, string key, Func<Task<T>> work)
    {
        try { return await work(); }
        catch (Exception e) when (e is AmazonServiceException or AmazonClientException or HttpRequestException or IOException or TimeoutException)
        {
            logger.LogError(e, "S3: no se pudo {Action} {Key}.", action, key);
            var code = (e as AmazonS3Exception)?.ErrorCode;
            throw new FileStoreException($"S3 no permitió {action}: {code ?? e.Message}", e);
        }
    }

    private static string CacheKey(string key) => "foto:" + key;
    public void Dispose() => _client?.Dispose();
}
