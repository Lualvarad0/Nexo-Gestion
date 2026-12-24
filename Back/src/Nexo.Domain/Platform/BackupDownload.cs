using Nexo.Domain.Common;

namespace Nexo.Domain.Platform;

/// <summary>
/// Descarga de un respaldo a la PC del administrador. <c>nexo.sh</c> crea la fila con el hash de un token de un solo uso y
/// <c>descargar-respaldo.ps1</c> la completa al terminar.
/// </summary>
public sealed class BackupDownload : Entity
{
    private BackupDownload() { }

    public string TokenHash { get; private set; } = "";
    public string FileName { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>Sin una copia reciente fuera del servidor, perder la instancia es perder los datos.</summary>
    public static bool Overdue(DateTimeOffset? last, DateTimeOffset now, int days = 7) => last is null || now - last > TimeSpan.FromDays(days);
}
