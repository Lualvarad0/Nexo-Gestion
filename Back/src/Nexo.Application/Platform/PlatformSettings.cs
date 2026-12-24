using System.Net;
using Nexo.Application.Common;

namespace Nexo.Application.Platform;

/// <summary>Apartado de la configuración. Los valores por defecto de cada clase son los que rigen mientras no se guarde.</summary>
public interface IPlatformSection
{
    static abstract string Section { get; }
}

public interface IPlatformSettings
{
    T Read<T>() where T : class, IPlatformSection, new();

    /// <summary>Falso mientras nadie haya guardado el apartado.</summary>
    bool IsSaved<T>() where T : class, IPlatformSection, new();

    /// <summary>Secreto descifrado, para usarlo dentro del servidor. Nunca se devuelve por la API.</summary>
    string? Secret<T>() where T : class, IPlatformSection, new();

    void Reload();
}

public sealed record GeneralSettings : IPlatformSection
{
    public static string Section => "general";
    public string Name { get; init; } = "Nexo Gestión";
    /// <summary>Vacío: el de <c>App:SupportEmail</c>.</summary>
    public string SupportEmail { get; init; } = "";
    /// <summary>Celular de Ecuador sin el prefijo, por ejemplo 991234567.</summary>
    public string SupportWhatsApp { get; init; } = "";
    public string TimeZone { get; init; } = "America/Guayaquil";
    public string Currency { get; init; } = "USD";
}

public sealed record BrandSettings : IPlatformSection
{
    public static string Section => "brand";
    public const string DefaultFooter = "Nexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador";
    public static readonly string[] Colors = ["#2563eb", "#14204a", "#7c3aed", "#0d9488", "#e11d48"];
    /// <summary>PNG cuadrado en base64, sin el prefijo data:. Vacío: la «N» de Nexo.</summary>
    public string Logo { get; init; } = "";
    public string Color { get; init; } = "#2563eb";
    public string Footer { get; init; } = DefaultFooter;
    public bool ShowDeveloper { get; init; } = true;
}

/// <summary>Las reglas que endurecen el acceso no se aplican hasta que se guarda el apartado por primera vez.</summary>
public sealed record SecuritySettings : IPlatformSection
{
    public static string Section => "security";
    /// <summary>Los intentos que admite Nexo mientras no se guarde el apartado.</summary>
    public const int UnsavedAttempts = 7;
    public DateOnly TwoFactorFrom { get; init; } = new(2027, 1, 6);
    public bool OwnersTwoFactor { get; init; }
    /// <summary>0 = siempre.</summary>
    public int ReauthMinutes { get; init; } = 15;
    /// <summary>Superadministradores, en minutos. A cada opción le corresponde una de empresa.</summary>
    public int IdleMinutes { get; init; } = 30;
    public int Attempts { get; init; } = 5;
    public bool NewDeviceEmail { get; init; } = true;
    public IReadOnlyList<string> Networks { get; init; } = [];

    /// <summary>30 min / 8 h, 15 min / 4 h o 1 h / 12 h.</summary>
    public int CompanyIdleMinutes => IdleMinutes switch { 15 => 240, 60 => 720, _ => 480 };
}

public sealed record SupportSettings : IPlatformSection
{
    public static string Section => "support";
    public int DefaultMinutes { get; init; } = 60;
    public int MaximumHours { get; init; } = 4;
    public bool NotifyOwner { get; init; } = true;
    public IReadOnlyList<string> Reasons { get; init; } = ["No le llegan las órdenes", "Configurar impresión", "Error al subir fotos", "Revisión de facturación"];
}

/// <summary>Secreto: la contraseña o clave del proveedor.</summary>
public sealed record MailSettings : IPlatformSection
{
    public static string Section => "mail";
    public string Provider { get; init; } = "other";
    public string Host { get; init; } = "";
    public int Port { get; init; } = 587;
    /// <summary>None, StartTls o SslOnConnect.</summary>
    public string Security { get; init; } = "StartTls";
    public string UserName { get; init; } = "";
    public string FromName { get; init; } = "Nexo Gestión";
    public string FromAddress { get; init; } = "";
    public string ReplyTo { get; init; } = "";
    /// <summary>Nombre del registro DKIM que dio el proveedor. Vacío: se prueban los que usa cada uno.</summary>
    public string DkimSelector { get; init; } = "";
}

/// <summary>Secreto: la clave de Evolution.</summary>
public sealed record IntegrationSettings : IPlatformSection
{
    public static string Section => "integrations";
    public const string DefaultUrl = "http://evolution:8080/";
    public string EvolutionUrl { get; init; } = DefaultUrl;
}

public sealed record ServerSettings : IPlatformSection
{
    public static string Section => "server";
    public const decimal LowCredit = 40;
    public const int WarnDays = 30;
    public decimal? Credit { get; init; }
    public DateOnly? FreePlanEnds { get; init; }

    public bool CreditLow => Credit < LowCredit;
    public bool EndsSoon(DateOnly today) => FreePlanEnds is { } end && end.DayNumber - today.DayNumber <= WarnDays;
}

public sealed record RetentionSettings : IPlatformSection
{
    public static string Section => "retention";
    public int ReminderDays { get; init; } = 7;
    public int HealthDays { get; init; } = 90;
    public int TestSpaceDays { get; init; } = 1;
    public int ArchivedMonths { get; init; } = 12;
}

public static class AllowedNetworks
{
    /// <summary>Acepta una IP o un rango CIDR. Devuelve la forma normalizada o null si no se entiende.</summary>
    public static string? Normalize(string value)
    {
        var text = value.Trim();
        if (IPAddress.TryParse(text, out var ip) && (text.Contains(':') || text.Count(c => c == '.') == 3)) return Plain(ip).ToString();
        // IPNetwork exige que el rango empiece en su primera dirección: 190.152.14.7/24 se guarda como 190.152.14.0/24.
        var parts = text.Split('/');
        if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var start) || !int.TryParse(parts[1], out var prefix)) return null;
        var bytes = start.GetAddressBytes();
        if (prefix < 1 || prefix > bytes.Length * 8) return null;
        for (var i = 0; i < bytes.Length; i++)
        {
            var bits = Math.Clamp(prefix - i * 8, 0, 8);
            bytes[i] &= (byte)(0xFF << (8 - bits));
        }
        return $"{new IPAddress(bytes)}/{prefix}";
    }

    /// <summary>Lista vacía: se entra desde cualquier red.</summary>
    public static bool Allows(IReadOnlyList<string> networks, IPAddress? address)
    {
        if (networks.Count == 0) return true;
        if (address is null) return false;
        var ip = Plain(address);
        return networks.Any(n => n.Contains('/') ? IPNetwork.TryParse(n, out var network) && network.Contains(ip) : IPAddress.TryParse(n, out var one) && one.Equals(ip));
    }

    private static IPAddress Plain(IPAddress ip) => ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;
}

public static class MailRules
{
    public sealed record Preset(string Key, string Name, string Host, int Port, string Security, IReadOnlyList<string> DkimSelectors, string? SpfHost);

    public static readonly IReadOnlyList<Preset> Presets =
    [
        new("brevo", "Brevo · 300 correos al día gratis", "smtp-relay.brevo.com", 587, "StartTls", ["brevo1", "brevo2", "mail"], "spf.brevo.com"),
        new("ses", "Amazon SES", "email-smtp.us-east-1.amazonaws.com", 587, "StartTls", [], "amazonses.com"),
        new("google", "Google Workspace / Gmail", "smtp.gmail.com", 587, "StartTls", ["google"], "_spf.google.com"),
        new("microsoft", "Microsoft 365", "smtp.office365.com", 587, "StartTls", ["selector1", "selector2"], "spf.protection.outlook.com"),
        new("other", "Otro SMTP", "", 587, "StartTls", ["default", "mail", "dkim"], null),
        new("mailpit", "Mailpit (pruebas)", "mailpit", 1025, "None", [], null),
    ];

    public static Preset Find(string key) => Presets.FirstOrDefault(p => p.Key == key) ?? Presets.Single(p => p.Key == "other");

    /// <summary>Proveedor que corresponde a un servidor escrito en el .env.</summary>
    public static string Guess(string host) =>
        host.Contains("amazonaws.com", StringComparison.OrdinalIgnoreCase) ? "ses" : Presets.FirstOrDefault(p => p.Host.Equals(host, StringComparison.OrdinalIgnoreCase))?.Key ?? "other";

    public static bool TestServer(string host) => host.Trim().TrimEnd('.').ToLowerInvariant() is "mailpit" or "localhost" or "::1" or "127.0.0.1";

    public static IReadOnlyList<string> Warnings(string host, int port, string security, bool production)
    {
        var warnings = new List<string>();
        if (production && TestServer(host)) warnings.Add("Los correos no le llegan a nadie: Mailpit es un buzón de pruebas dentro del servidor.");
        if (port == 25) warnings.Add("AWS bloquea el puerto 25. Usa 587 con STARTTLS.");
        if (security == "None" && !TestServer(host)) warnings.Add("Sin cifrado, la clave y los correos viajan a la vista. Usa STARTTLS o SSL/TLS.");
        return warnings;
    }
}

/// <summary>Aspecto de Nexo en los correos.</summary>
public sealed record PlatformBrand(string Name, string Color, byte[]? Logo, string? Footer)
{
    public static readonly PlatformBrand Default = new("Nexo Gestión", "#2563eb", null, null);

    public static PlatformBrand From(IPlatformSettings settings)
    {
        var brand = settings.Read<BrandSettings>();
        return new(settings.Read<GeneralSettings>().Name, brand.Color, brand.Logo.Length == 0 ? null : Convert.FromBase64String(brand.Logo),
            settings.IsSaved<BrandSettings>() && brand.Footer.Length > 0 ? brand.Footer : null);
    }
}

/// <summary>Preferencias de cada superadministrador.</summary>
public sealed record PlatformPreferences : IPlatformSection
{
    public static string Section => "preferences";
    public static readonly string[] Homes = ["panel", "empresas", "soporte", "estado"];
    public string Home { get; init; } = "panel";
    public bool HideTestSpaces { get; init; } = true;
    public bool Compact { get; init; }
    public string Theme { get; init; } = "light";
}

public sealed record AlertChannels(bool App, bool Push, bool Email);

/// <summary>Avisos de cada superadministrador. Los canales con candado se encienden siempre, diga lo que diga lo guardado.</summary>
public sealed record PlatformAlertSettings : IPlatformSection
{
    public sealed record Topic(string Key, string Name, AlertChannels Default, AlertChannels Locked);

    public static string Section => "alerts";
    public const string Service = "service", Audit = "audit", Backup = "backup", Logins = "logins", Activated = "activated", Invitation = "invitation",
        Ticket = "ticket", Capacity = "capacity", Digest = "digest";

    private static readonly AlertChannels None = new(false, false, false);
    public static readonly IReadOnlyList<Topic> Topics =
    [
        new(Service, "Un servicio se cae", new(true, true, true), new(true, false, true)),
        new(Audit, "Falla la verificación de Auditoría", new(true, true, true), new(true, true, true)),
        new(Backup, "Falla la copia de seguridad", new(true, true, true), new(true, false, true)),
        new(Logins, "Intentos fallidos o cuenta bloqueada", new(true, true, false), new(true, false, false)),
        new(Activated, "Una empresa activó su cuenta", new(true, true, false), None),
        new(Invitation, "Una invitación venció", new(true, false, true), None),
        new(Ticket, "Ticket sin respuesta por más de 24 h", new(true, true, true), None),
        new(Capacity, "Empresa al límite de su plan", new(true, false, false), None),
        new(Digest, "Resumen diario · 08:00", new(false, false, true), None),
    ];

    public IReadOnlyDictionary<string, AlertChannels> Channels { get; init; } = new Dictionary<string, AlertChannels>();
    public bool Quiet { get; init; } = true;

    public AlertChannels For(string key)
    {
        var topic = Topics.Single(t => t.Key == key);
        var chosen = Channels.GetValueOrDefault(key) ?? topic.Default;
        return new(chosen.App || topic.Locked.App, chosen.Push || topic.Locked.Push, chosen.Email || topic.Locked.Email);
    }

    /// <summary>Todos los avisos con sus candados aplicados.</summary>
    public PlatformAlertSettings Complete() => this with { Channels = Topics.ToDictionary(t => t.Key, t => For(t.Key)) };
}
