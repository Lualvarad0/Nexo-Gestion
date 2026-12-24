using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Nexo.Domain.Common;

/// <summary>Último filtro antes de guardar en la auditoría: ningún campo secreto se guarda con su valor.</summary>
public static partial class AuditSecrets
{
    public const string Hidden = "••••••";

    public static AuditChange Mask(AuditChange change) => SecretField().IsMatch(change.Field)
        ? change with { Before = change.Before is null ? null : Hidden, After = change.After is null ? null : Hidden }
        : change with { Before = Mask(change.Before), After = Mask(change.After) };

    /// <summary>En texto libre oculta «contraseña: …», «token=…» y los valores con forma de token.</summary>
    [return: NotNullIfNotNull(nameof(text))]
    public static string? Mask(string? text) => text is null
        ? null
        : TokenShape().Replace(SecretAssignment().Replace(text, m => m.Groups[1].Value + Hidden), Hidden);

    [GeneratedRegex(@"password|passwd|contrase|secret|token|clave|hash|totp|otp\b|\bpin\b|api.?key|signing.?key|private.?key|credential|credencial|cookie|connection.?string|patr[oó]n de desbloqueo",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretField();

    [GeneratedRegex(@"((?:password|passwd|pwd|contrase[nñ]a|clave|token|secret[oa]?|pin|api.?key|c[oó]digo totp)(?:\s+(?:temporal|nueva|nuevo|actual))?\s*(?:[:=]|\bes\b|\bfue\b)\s*)\S+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretAssignment();

    // JWT, claves de AWS, «Bearer …» y cadenas largas en hexadecimal o Base64 (los GUID llevan guiones y no coinciden).
    [GeneratedRegex(@"eyJ[\w-]+\.[\w-]+(?:\.[\w-]+)?|\bAKIA[0-9A-Z]{16}\b|(?<=\bBearer\s)\S+|\b[0-9a-fA-F]{40,}\b|(?<![\w/+-])(?=[\w/+-]*\d)(?=[\w/+-]*[a-z])(?=[\w/+-]*[A-Z])[\w/+-]{40,}={0,2}",
        RegexOptions.CultureInvariant)]
    private static partial Regex TokenShape();
}
