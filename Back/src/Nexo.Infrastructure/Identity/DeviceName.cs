using System.Text.RegularExpressions;

namespace Nexo.Infrastructure.Identity;

/// <summary>Nombre del navegador y del sistema a partir del User-Agent.</summary>
internal static partial class DeviceName
{
    /// <summary>Por ejemplo «Chrome en Windows». Sin versión, para reconocer el mismo dispositivo tras una actualización.</summary>
    public static string Short(string? agent)
    {
        if (string.IsNullOrWhiteSpace(agent)) return "Dispositivo desconocido";
        return $"{Browser(agent)} en {System(agent)}";
    }

    /// <summary>Por ejemplo «Chrome 131 · Windows».</summary>
    public static string? Detailed(string? agent)
    {
        if (string.IsNullOrWhiteSpace(agent)) return null;
        var browser = Browser(agent);
        var version = VersionPattern().Matches(agent).FirstOrDefault(m => m.Groups[1].Value == browser switch
        {
            "Edge" => "Edg", "Opera" => "OPR", "Safari" => "Version", _ => browser,
        });
        return $"{browser}{(version is null ? "" : " " + version.Groups[2].Value)} · {System(agent)}";
    }

    private static string Browser(string agent) => agent.Contains("Edg/") ? "Edge"
        : agent.Contains("OPR/") ? "Opera"
        : agent.Contains("Firefox/") ? "Firefox"
        : agent.Contains("Chrome/") ? "Chrome"
        : agent.Contains("Safari/") ? "Safari"
        : "Navegador";

    private static string System(string agent) => agent.Contains("Android") ? "Android"
        : agent.Contains("iPhone") || agent.Contains("iPad") ? "iOS"
        : agent.Contains("Windows") ? "Windows"
        : agent.Contains("Mac OS") ? "macOS"
        : agent.Contains("Linux") ? "Linux"
        : "otro sistema";

    [GeneratedRegex(@"\b(Edg|OPR|Firefox|Chrome|Version)/(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
