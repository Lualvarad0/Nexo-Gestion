using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Common;
using Nexo.Domain.Customers;
using Nexo.Infrastructure.Services;

namespace Nexo.Api.Modules.PlatformSettings;

/// <summary>Quién guarda y contra qué se compara.</summary>
internal sealed record SaveContext(DateOnly Today, IPAddress? Address, IAppLinks Links);

/// <summary>
/// Qué se acepta en cada apartado y cómo se cuenta en Auditoría. <see cref="Current"/> es lo que rige hoy: lo guardado o, si
/// no hay, lo que viene del servidor.
/// </summary>
internal abstract class SettingsSection(string key, string name)
{
    public string Key => key;
    public string Name => name;
    /// <summary>Se guarda aparte para cada superadministrador.</summary>
    public bool Personal { get; init; }

    public abstract object Defaults(MailServer mail);
    public abstract object? Parse(string json);
    /// <summary>Limpia los valores y anota los errores por campo, con el mismo nombre que usa la web.</summary>
    public abstract object Check(object value, object current, SaveContext context, Dictionary<string, string[]> errors);
    public abstract IReadOnlyList<AuditChange> Changes(object before, object after);
    /// <summary>Lo guardado sirve para otro destino: mandar la clave anterior a un servidor distinto la expondría.</summary>
    public virtual bool SecretStillFits(object before, object after) => true;
    public virtual string? SecretName => null;
}

internal sealed class SettingsSection<T>(string key, string name, Func<T, T, SaveContext, Action<string, string>, T> check, params (string Label, Func<T, string> Show)[] fields)
    : SettingsSection(key, name) where T : class, IPlatformSection, new()
{
    public Func<MailServer, T>? FromServer { get; init; }
    public Func<T, T, bool>? KeepSecret { get; init; }
    public string? Secret { get; init; }
    public override string? SecretName => Secret;

    public override object Defaults(MailServer mail) => FromServer?.Invoke(mail) ?? new T();
    public override object? Parse(string json) => JsonSerializer.Deserialize<T>(json, PlatformSettingsStore.Json);
    public override object Check(object value, object current, SaveContext context, Dictionary<string, string[]> errors) =>
        check((T)value, (T)current, context, (field, text) => errors.TryAdd(field, [text]));
    public override bool SecretStillFits(object before, object after) => KeepSecret?.Invoke((T)before, (T)after) ?? true;

    public override IReadOnlyList<AuditChange> Changes(object before, object after) =>
        [.. fields.Select(f => new AuditChange(f.Label, Cut(f.Show((T)before)), Cut(f.Show((T)after)))).Where(c => c.Before != c.After)];

    private static string Cut(string text) => text.Length <= 300 ? text : text[..299] + "…";
}

internal static partial class SettingsRules
{
    public static readonly string[] TimeZones = ["America/Guayaquil", "Pacific/Galapagos", "America/Bogota", "America/Lima"];
    public static readonly string[] Currencies = ["USD", "COP", "PEN"];
    private const int LogoBytes = 200_000;

    private static string Yes(bool value) => value ? "Sí" : "No";
    private static string Trim(string? value) => (value ?? "").Trim();
    private static bool Email(string value) => value.Length <= 200 && EmailRules.IsWellFormed(value);
    private static string Hours(int minutes) => minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes} min";
    private static string Date(DateOnly? date) => date?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";

    public static readonly IReadOnlyList<SettingsSection> All =
    [
        new SettingsSection<GeneralSettings>(GeneralSettings.Section, "General", (value, _, _, error) =>
            {
                var phone = Trim(value.SupportWhatsApp);
                var mobile = phone.Length == 0 ? "" : Customer.NormalizeMobile(phone);
                var clean = value with { Name = Trim(value.Name), SupportEmail = Trim(value.SupportEmail).ToLowerInvariant(), SupportWhatsApp = mobile ?? phone };
                if (clean.Name.Length is < 2 or > 40) error("name", "Escribe un nombre de 2 a 40 caracteres.");
                if (!Email(clean.SupportEmail)) error("supportEmail", "Escribe un correo válido.");
                if (mobile is null) error("supportWhatsApp", "Escribe un celular válido, por ejemplo 99 999 9999.");
                if (!TimeZones.Contains(clean.TimeZone)) error("timeZone", "Elige una zona horaria de la lista.");
                if (!Currencies.Contains(clean.Currency)) error("currency", "Elige una moneda de la lista.");
                return clean;
            }, ("Nombre", v => v.Name), ("Correo de soporte", v => v.SupportEmail), ("WhatsApp de soporte", v => v.SupportWhatsApp), ("Zona horaria", v => v.TimeZone), ("Moneda", v => v.Currency)),

        new SettingsSection<BrandSettings>(BrandSettings.Section, "Marca", (value, _, _, error) =>
            {
                var clean = value with { Logo = Trim(value.Logo), Color = Trim(value.Color).ToLowerInvariant(), Footer = Trim(value.Footer) };
                if (clean.Logo.Length > 0 && !SquarePng(clean.Logo)) error("logo", "El logo debe ser una imagen cuadrada de hasta 200 KB.");
                if (!BrandSettings.Colors.Contains(clean.Color)) error("color", "Elige un color de la lista.");
                if (clean.Footer.Length is 0 or > 160) error("footer", "Escribe un pie de hasta 160 caracteres.");
                return clean;
            }, ("Logo", v => v.Logo.Length == 0 ? "Inicial de Nexo" : $"Imagen de {Math.Max(1, v.Logo.Length * 3 / 4 / 1024)} KB"), ("Color", v => v.Color), ("Pie legal", v => v.Footer),
            ("Mostrar «Desarrollado por»", v => Yes(v.ShowDeveloper))),

        new SettingsSection<SecuritySettings>(SecuritySettings.Section, "Acceso y seguridad", (value, current, context, error) =>
            {
                var networks = (value.Networks ?? []).Select(n => (Text: n, Network: AllowedNetworks.Normalize(n ?? ""))).ToList();
                var clean = value with { Networks = [.. networks.Select(n => n.Network ?? n.Text).Distinct()] };
                if (DateRules.Check(DateField.Agenda, clean.TwoFactorFrom, context.Today, current.TwoFactorFrom) is { } date) error("twoFactorFrom", date.Message);
                if (clean.ReauthMinutes is not (0 or 15 or 60)) error("reauthMinutes", "Elige una opción de la lista.");
                if (clean.IdleMinutes is not (15 or 30 or 60)) error("idleMinutes", "Elige una opción de la lista.");
                if (clean.Attempts is not (3 or 5 or 10)) error("attempts", "Elige una opción de la lista.");
                if (networks.Find(n => n.Network is null) is { Text: { } bad }) error("networks", $"«{(bad.Length > 40 ? bad[..40] : bad)}» no es una IP ni un rango. Ejemplos: 190.152.14.7 o 190.152.14.0/24.");
                else if (networks.Count > 20) error("networks", "Puedes guardar hasta 20 redes.");
                else if (!AllowedNetworks.Allows(clean.Networks, context.Address)) error("networks", $"La lista te dejaría fuera: agrega tu IP actual ({context.Address}).");
                return clean;
            }, ("Dos pasos obligatorio desde", v => Date(v.TwoFactorFrom)), ("Dos pasos para propietarios", v => Yes(v.OwnersTwoFactor)),
            ("Confirmar acciones críticas", v => v.ReauthMinutes == 0 ? "Siempre" : "Cada " + Hours(v.ReauthMinutes)), ("Cierre por inactividad", v => $"{Hours(v.IdleMinutes)} / {Hours(v.CompanyIdleMinutes)}"),
            ("Intentos antes de bloquear", v => v.Attempts.ToString(CultureInfo.InvariantCulture)), ("Avisar de dispositivos nuevos", v => Yes(v.NewDeviceEmail)),
            ("Redes permitidas", v => v.Networks.Count == 0 ? "Cualquiera" : string.Join(", ", v.Networks))),

        new SettingsSection<SupportSettings>(SupportSettings.Section, "Modo soporte", (value, _, _, error) =>
            {
                var clean = value with { Reasons = [.. (value.Reasons ?? []).Select(Trim).Where(r => r.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)] };
                if (clean.DefaultMinutes is not (30 or 60 or 120)) error("defaultMinutes", "Elige 30 minutos, 1 hora o 2 horas.");
                if (clean.MaximumHours is not (2 or 4 or 8)) error("maximumHours", "Elige 2, 4 u 8 horas.");
                if (clean.Reasons.Count > 12 || clean.Reasons.Any(r => r.Length > 60)) error("reasons", "Guarda hasta 12 motivos de 60 caracteres cada uno.");
                return clean;
            }, ("Duración por defecto", v => Hours(v.DefaultMinutes)), ("Máximo con ampliaciones", v => $"{v.MaximumHours} h"), ("Avisar al propietario", v => Yes(v.NotifyOwner)),
            ("Motivos frecuentes", v => string.Join(", ", v.Reasons))),

        new SettingsSection<MailSettings>(MailSettings.Section, "Correo saliente", (value, _, _, error) =>
            {
                var clean = value with
                {
                    Provider = MailRules.Find(Trim(value.Provider)).Key, Host = Trim(value.Host).ToLowerInvariant(), UserName = Trim(value.UserName), FromName = Trim(value.FromName),
                    FromAddress = Trim(value.FromAddress).ToLowerInvariant(), ReplyTo = Trim(value.ReplyTo).ToLowerInvariant(), DkimSelector = Trim(value.DkimSelector).ToLowerInvariant(),
                };
                if (clean.Host.Length > 200 || Uri.CheckHostName(clean.Host) == UriHostNameType.Unknown) error("host", "Escribe el servidor sin https://, por ejemplo smtp.ejemplo.com.");
                if (clean.Port is < 1 or > 65535) error("port", "Escribe un puerto entre 1 y 65535.");
                if (clean.Security is not ("None" or "StartTls" or "SslOnConnect")) error("security", "Elige una opción de la lista.");
                if (clean.UserName.Length > 200) error("userName", "El usuario admite hasta 200 caracteres.");
                if (clean.FromName.Length is 0 or > 80) error("fromName", "Escribe el nombre que verán tus clientes.");
                if (!Email(clean.FromAddress)) error("fromAddress", "Escribe un correo válido.");
                if (clean.ReplyTo.Length > 0 && !Email(clean.ReplyTo)) error("replyTo", "Escribe un correo válido o déjalo vacío.");
                if (clean.DkimSelector.Length > 0 && !Selector().IsMatch(clean.DkimSelector)) error("dkimSelector", "Escribe solo el nombre, sin «._domainkey».");
                return clean;
            }, ("Proveedor", v => MailRules.Find(v.Provider).Name), ("Servidor", v => v.Host), ("Puerto", v => v.Port.ToString(CultureInfo.InvariantCulture)),
            ("Cifrado", v => v.Security switch { "StartTls" => "STARTTLS", "SslOnConnect" => "SSL/TLS", _ => "Ninguno" }), ("Usuario", v => v.UserName),
            ("Remitente", v => $"{v.FromName} <{v.FromAddress}>"), ("Responder a", v => v.ReplyTo), ("Registro DKIM", v => v.DkimSelector))
        {
            Secret = "Clave del correo",
            FromServer = mail => new MailSettings
            {
                Provider = MailRules.Guess(mail.Environment.Host), Host = mail.Environment.Host, Port = mail.Environment.Port,
                Security = mail.Environment.Security, UserName = mail.Environment.UserName ?? "",
                FromName = mail.Environment.FromName, FromAddress = mail.Environment.FromAddress,
            },
            KeepSecret = (before, after) => before.Host == after.Host && before.UserName == after.UserName,
        },

        new SettingsSection<IntegrationSettings>(IntegrationSettings.Section, "Integraciones", (value, _, _, error) =>
            {
                var text = Trim(value.EvolutionUrl);
                if (!Uri.TryCreate(text, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https") || url.UserInfo.Length > 0 || url.Query.Length > 0 || url.Fragment.Length > 0 || text.Length > 200)
                {
                    error("evolutionUrl", "Escribe la dirección completa, por ejemplo http://evolution:8080.");
                    return value with { EvolutionUrl = text };
                }
                return value with { EvolutionUrl = url.AbsoluteUri.TrimEnd('/') + "/" };
            }, ("Servidor de WhatsApp", v => v.EvolutionUrl))
        {
            Secret = "Clave de Evolution", KeepSecret = (before, after) => before.EvolutionUrl == after.EvolutionUrl,
        },

        new SettingsSection<ServerSettings>(ServerSettings.Section, "Servidor y costos", (value, current, context, error) =>
            {
                if (value.Credit is < 0 or > 100_000) error("credit", "Escribe un crédito entre 0 y 100 000 USD.");
                if (DateRules.Check(DateField.Agenda, value.FreePlanEnds, context.Today, current.FreePlanEnds) is { } date) error("freePlanEnds", date.Message);
                return value.Credit is { } credit ? value with { Credit = Math.Round(credit, 2) } : value;
            }, ("Crédito restante de AWS", v => v.Credit is { } credit ? "$" + credit.ToString("N2", CultureInfo.GetCultureInfo("es-EC")) : ""), ("Fin del plan gratuito", v => Date(v.FreePlanEnds))),

        new SettingsSection<RetentionSettings>(RetentionSettings.Section, "Copias y retención", (value, _, _, error) =>
            {
                if (value.ReminderDays is not (7 or 14)) error("reminderDays", "Elige una opción de la lista.");
                if (value.HealthDays is not (30 or 90 or 180)) error("healthDays", "Elige una opción de la lista.");
                if (value.TestSpaceDays is not (1 or 2 or 7)) error("testSpaceDays", "Elige una opción de la lista.");
                if (value.ArchivedMonths is not (6 or 12)) error("archivedMonths", "Elige una opción de la lista.");
                return value;
            }, ("Recordar la descarga", v => $"Cada {v.ReminderDays} días"), ("Historial de Estado del sistema", v => $"{v.HealthDays} días"),
            ("Espacios de prueba", v => v.TestSpaceDays == 1 ? "1 día" : $"{v.TestSpaceDays} días"), ("Empresas archivadas", v => $"{v.ArchivedMonths} meses")),

        new SettingsSection<PlatformAlertSettings>(PlatformAlertSettings.Section, "Mis avisos", (value, _, _, _) =>
                (value with { Channels = value.Channels ?? new Dictionary<string, AlertChannels>() }).Complete(),
            [.. PlatformAlertSettings.Topics.Select(t => ((string, Func<PlatformAlertSettings, string>))(t.Name, v => Channels(v.For(t.Key)))), ("Horario silencioso", v => Yes(v.Quiet))]) { Personal = true },

        new SettingsSection<PlatformPreferences>(PlatformPreferences.Section, "Mis preferencias", (value, _, _, error) =>
            {
                if (!PlatformPreferences.Homes.Contains(value.Home)) error("home", "Elige una página de la lista.");
                return value with { Theme = "light" };
            }, ("Página de inicio", v => v.Home), ("Ocultar espacios de prueba", v => Yes(v.HideTestSpaces)), ("Vista compacta", v => Yes(v.Compact))) { Personal = true },
    ];

    private static string Channels(AlertChannels c) =>
        string.Join(", ", new[] { (c.App, "Nexo"), (c.Push, "Push"), (c.Email, "Correo") }.Where(x => x.Item1).Select(x => x.Item2)) is { Length: > 0 } text ? text : "Ninguno";

    /// <summary>La web convierte SVG y PNG a un PNG cuadrado antes de enviarlo; aquí solo se acepta ese formato.</summary>
    internal static bool SquarePng(string base64)
    {
        if (base64.Length > LogoBytes * 4 / 3 + 4) return false;
        var bytes = new byte[base64.Length];
        if (!Convert.TryFromBase64String(base64, bytes, out var length) || length < 33) return false;
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (!bytes.AsSpan(0, 8).SequenceEqual(signature) || !bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8)) return false;
        var width = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16));
        return width == BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20)) && width is >= 32 and <= 1024;
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,62}$")]
    private static partial Regex Selector();
}
