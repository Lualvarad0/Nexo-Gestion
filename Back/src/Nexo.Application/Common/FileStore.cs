namespace Nexo.Application.Common;

/// <summary>
/// Almacén de fotos y archivos fuera de la base (Amazon S3). Lo que sube una persona se guarda primero en la base, junto con
/// su registro, y <c>MoveFilesJob</c> lo pasa al almacén en menos de un minuto. Sin almacén configurado, se queda en la base.
/// </summary>
public interface IFileStore
{
    bool Enabled { get; }
    Task WriteAsync(string key, byte[] content, string mime, CancellationToken ct);
    /// <exception cref="FileStoreException">El almacén no respondió o el archivo no existe.</exception>
    Task<byte[]> ReadAsync(string key, CancellationToken ct);
    /// <summary>La foto como <c>data:</c>. Si el almacén no responde devuelve nulo: una foto no debe impedir entrar ni consultar.</summary>
    Task<string?> PhotoAsync(string? pending, string? key, CancellationToken ct);
    /// <summary>Borra sin fallar: si no se puede, queda anotado en los registros.</summary>
    Task DeleteAsync(string? key);
    Task DeleteCompanyAsync(Guid company);
    /// <summary>Comprueba que el almacén responda y acepte las credenciales.</summary>
    Task CheckAsync(CancellationToken ct);
}

public sealed class FileStoreException(string message, Exception? inner = null) : Exception(message, inner);

public static class FileStoreReads
{
    /// <summary>El archivo, esté todavía en la base o ya en el almacén.</summary>
    public static async Task<byte[]?> LoadAsync(this IFileStore store, byte[]? content, string? key, CancellationToken ct) =>
        content ?? (key is null ? null : await store.ReadAsync(key, ct));
}
