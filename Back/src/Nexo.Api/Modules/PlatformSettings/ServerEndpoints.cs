using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Persistence;
using Nexo.Infrastructure.Services;

namespace Nexo.Api.Modules.PlatformSettings;

internal sealed record SettingsNotice(string Section, string Text);

/// <summary>Lo que se ve del servidor. Todo es de solo lectura: los cambios se hacen por SSH o en la consola de AWS.</summary>
internal static class ServerEndpoints
{
    /// <summary>Costo mensual estimado en us-east-1 con 30 GB gp3 e IPv4 pública (docs/despliegue-aws.md).</summary>
    private static readonly Dictionary<string, (string Size, decimal Monthly)> Instances = new(StringComparer.Ordinal)
    {
        ["t3.small"] = ("2 GB", 21.23m), ["c7i-flex.large"] = ("4 GB", 67.95m),
    };

    public static void Map(RouteGroupBuilder settings)
    {
        settings.MapGet("/notices", async (NexoSystem system, IPlatformSettings store, MailServer mail, IHostEnvironment env, Evolution evolution, IMemoryCache cache, CancellationToken ct) =>
            Results.Ok(await NoticesAsync(system, store, mail, env.IsProduction(), evolution, cache, ct)));

        settings.MapGet("/access", async (HttpContext http, NexoSystem system, CancellationToken ct) =>
        {
            var admins = await system.Db.Users.AsNoTracking().Where(u => u.IsPlatformAdmin && (u.LockoutEnd == null || u.LockoutEnd < Nexo.Infrastructure.Identity.AppUser.DisabledUntil))
                .Select(u => new { u.Id, u.TwoFactorEnabled }).ToListAsync(ct);
            var ip = http.Connection.RemoteIpAddress;
            return Results.Ok(new
            {
                Ip = ip is { IsIPv4MappedToIPv6: true } ? ip.MapToIPv4().ToString() : ip?.ToString(),
                MyTwoFactor = admins.Any(a => a.Id == system.User.UserId && a.TwoFactorEnabled), AdminsWithoutTwoFactor = admins.Count(a => !a.TwoFactorEnabled), Admins = admins.Count,
            });
        });

        settings.MapGet("/server", (IConfiguration config, IPlatformSettings store) =>
        {
            var type = config["Server:Instance"];
            var known = type is not null && Instances.TryGetValue(type, out var instance) ? instance : default;
            var disk = new DriveInfo(Path.GetPathRoot(Path.GetTempPath())!);
            var credit = store.Read<ServerSettings>().Credit;
            return Results.Ok(new
            {
                Provider = Blank(config["Server:Provider"]), Region = Blank(config["Server:Region"]), Instance = Blank(type), Memory = known.Size,
                MonthlyCost = known.Monthly == 0 ? (decimal?)null : known.Monthly, CreditMonths = known.Monthly == 0 || credit is null ? null : (decimal?)Math.Round(credit.Value / known.Monthly, 1),
                DiskFreeGb = Math.Round(disk.AvailableFreeSpace / 1073741824d, 1), DiskTotalGb = Math.Round(disk.TotalSize / 1073741824d, 1),
                StartedAt = new DateTimeOffset(System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime(), TimeSpan.Zero),
                ServerSettings.LowCredit, ServerSettings.WarnDays,
            });
        });

        settings.MapGet("/domain", async (IConfiguration config, CancellationToken ct) =>
        {
            var url = new Uri(config["App:PublicUrl"] ?? "http://localhost");
            var address = url.IsLoopback ? null : await AddressAsync(url.Host, ct);
            var certificate = url.Scheme == "https" ? await CertificateAsync(config["Server:TlsEndpoint"] ?? "caddy:443", url.Host, ct) : null;
            return Results.Ok(new
            {
                url.Host, Https = url.Scheme == "https", Ip = Mask(address), CertificateIssuer = certificate?.Issuer, CertificateExpiresAt = certificate?.ExpiresAt,
            });
        });

        settings.MapGet("/database", async (NexoSystem system, IConfiguration config, CancellationToken ct) =>
        {
            var host = new Npgsql.NpgsqlConnectionStringBuilder(config.GetConnectionString("Nexo")).Host;
            var facts = await system.Db.Database.SqlQuery<DatabaseFacts>($"""
                select current_setting('server_version') as version, pg_database_size(current_database()) as size,
                  (select count(*) from pg_stat_activity where backend_type = 'client backend') as connections, current_setting('max_connections')::int as max_connections,
                  (select count(*) from pg_class c join pg_namespace n on n.oid = c.relnamespace where n.nspname = 'public' and c.relkind = 'r' and c.relrowsecurity) as protected,

                  coalesce((select rolsuper or rolbypassrls from pg_roles where rolname = 'nexo_app'), true) as app_bypasses
                """).SingleAsync(ct);
            var applied = (await system.Db.Database.GetAppliedMigrationsAsync(ct)).ToList();
            return Results.Ok(new
            {
                Version = facts.Version.Split(' ')[0], Location = host switch { "nexo-db" => "Proyecto nexo-bd, en este servidor", "db" or "localhost" => "En este mismo servidor", _ => "Proveedor externo" },
                SizeMb = Math.Round(facts.Size / 1048576d, 1), facts.Connections, facts.MaxConnections, Migrations = applied.Count, Pending = system.Db.Database.GetMigrations().Except(applied).Count(),
                LastMigration = applied.LastOrDefault(), RlsTables = facts.Protected, RlsActive = facts is { AppBypasses: false, Protected: > 0 },
            });
        });

        settings.MapGet("/versions", async (NexoSystem system, CancellationToken ct) =>
        {
            var releases = await system.Db.Set<SystemHealthSnapshot>().AsNoTracking().Where(s => s.Service == "release").OrderByDescending(s => s.At).Take(6)
                .Select(s => new { s.Build, s.At }).ToListAsync(ct);
            var (version, commit) = Split(HealthHistory.Build);
            return Results.Ok(new
            {
                Version = version, Commit = commit, DeployedAt = releases.FirstOrDefault(r => r.Build == HealthHistory.Build)?.At,
                Previous = releases.Where(r => r.Build != HealthHistory.Build).Take(5).Select(r => { var (v, c) = Split(r.Build); return new { Version = v, Commit = c, r.At }; }),
            });
        });

        settings.MapGet("/retention", async (NexoSystem system, IPlatformSettings store, IConfiguration config, CancellationToken ct) =>
        {
            var retention = store.Read<RetentionSettings>();
            var now = system.Clock.GetUtcNow();
            var archivedBefore = now.AddMonths(-retention.ArchivedMonths);
            return Results.Ok(new
            {
                Backups = await BackupEndpoints.ReadAsync(system.Db, now, retention.ReminderDays, ct),
                Hour = config.GetValue("Server:BackupHour", 2), Keep = config.GetValue("Server:BackupKeep", 7),
                TestSpaces = await system.Db.Companies.CountAsync(c => c.IsTest, ct), Archived = await system.Db.Companies.CountAsync(c => c.Status == CompanyStatus.Archived, ct),
                ArchivedDue = await system.Db.Companies.CountAsync(c => c.Status == CompanyStatus.Archived &&
                    system.Db.AuditLogs.Where(a => a.CompanyId == c.Id && a.Action == "company.archived").Max(a => (DateTimeOffset?)a.OccurredAt) < archivedBefore, ct),
            });
        });
    }

    private sealed record DatabaseFacts(string Version, long Size, long Connections, int MaxConnections, long Protected, bool AppBypasses);

    public static async Task<IReadOnlyList<SettingsNotice>> NoticesAsync(NexoSystem system, IPlatformSettings store, MailServer mail, bool production, Evolution evolution, IMemoryCache cache, CancellationToken ct)
    {
        var notices = new List<SettingsNotice>();
        if (HealthRules.TestMail(production, mail.Current.Host)) notices.Add(new(MailSettings.Section, "Modo pruebas"));
        else if (mail.Current.Port == 25) notices.Add(new(MailSettings.Section, "AWS bloquea el puerto 25"));
        var whatsapp = await IntegrationEndpoints.WhatsAppAsync(evolution, cache, ct);
        if (whatsapp.State != "ok") notices.Add(new(IntegrationSettings.Section, whatsapp.State == "off" ? "WhatsApp sin configurar" : "WhatsApp sin respuesta"));
        if (!store.IsSaved<SecuritySettings>()) notices.Add(new(SecuritySettings.Section, "Reglas sin activar"));
        var server = store.Read<ServerSettings>();
        var today = DateRules.Today(system.Clock);
        if (server.FreePlanEnds is { } end && server.EndsSoon(today))
            notices.Add(new(ServerSettings.Section, end < today ? "Venció el plan gratuito" : end == today ? "El plan gratuito vence hoy" : $"El plan gratuito vence en {end.DayNumber - today.DayNumber} {(end.DayNumber - today.DayNumber == 1 ? "día" : "días")}"));
        else if (server.CreditLow) notices.Add(new(ServerSettings.Section, "Queda poco crédito"));
        var backups = await BackupEndpoints.ReadAsync(system.Db, system.Clock.GetUtcNow(), store.Read<RetentionSettings>().ReminderDays, ct);
        if (backups.Last is { Ok: false }) notices.Add(new(RetentionSettings.Section, "Falló la última copia"));
        else if (backups.Overdue) notices.Add(new(RetentionSettings.Section, "Copias solo en el servidor"));
        return notices;
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static (string Version, string? Commit) Split(string build)
    {
        var parts = build.Split('@', 2);
        var version = System.Version.TryParse(parts[0], out var v) ? $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}" : parts[0];
        return (version, parts.Length < 2 || parts[1].Contains("identificar", StringComparison.Ordinal) ? null : parts[1][..Math.Min(8, parts[1].Length)]);
    }

    /// <summary>Muestra solo la primera mitad de la dirección.</summary>
    internal static string? Mask(IPAddress? address)
    {
        if (address is null) return null;
        if (address.AddressFamily == AddressFamily.InterNetworkV6) return string.Join(':', address.ToString().Split(':').Take(2)) + ":••••";
        var parts = address.ToString().Split('.');
        return $"{parts[0]}.{parts[1]}.••.••";
    }

    private static async Task<IPAddress?> AddressAsync(string host, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try { return (await Dns.GetHostAddressesAsync(host, timeout.Token)).OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).FirstOrDefault(); }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException && !ct.IsCancellationRequested) { return null; }
    }

    /// <summary>Lee el certificado que entrega Caddy. No se envía nada por esta conexión, por eso no hace falta validarlo.</summary>
    private static async Task<(string Issuer, DateTimeOffset ExpiresAt)?> CertificateAsync(string endpoint, string host, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        var parts = endpoint.Split(':');
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(parts[0], int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture), timeout.Token);
            X509Certificate2? found = null;
            await using var tls = new SslStream(client.GetStream(), false, (_, certificate, _, _) =>
            {
                found = certificate is null ? null : X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
                return true;
            });
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host }, timeout.Token);
            using (found) return found is null ? null : (found.GetNameInfo(X509NameType.SimpleName, true), new DateTimeOffset(found.NotAfter.ToUniversalTime(), TimeSpan.Zero));
        }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException or System.Security.Authentication.AuthenticationException && !ct.IsCancellationRequested) { return null; }
    }
}

internal static class BrandEndpoints
{
    /// <summary>Lo necesitan la pantalla de acceso y los portales, antes de iniciar sesión.</summary>
    public static void MapPublicBrand(this RouteGroupBuilder api) => api.MapGet("/public/brand", (IPlatformSettings settings, IAppLinks links, HttpContext http) =>
    {
        var (general, brand) = (settings.Read<GeneralSettings>(), settings.Read<BrandSettings>());
        http.Response.Headers.CacheControl = "no-cache";
        return Results.Ok(new
        {
            general.Name, brand.Color, Logo = brand.Logo.Length == 0 ? null : "data:image/png;base64," + brand.Logo, brand.ShowDeveloper,
            links.SupportEmail, SupportWhatsApp = general.SupportWhatsApp.Length == 0 ? null : general.SupportWhatsApp,
        });
    }).WithTags("Plataforma").AllowAnonymous();
}
