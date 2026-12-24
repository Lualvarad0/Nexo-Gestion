using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Hangfire;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Nexo.Api.Identity;
using Nexo.Application.Common;
using Nexo.Application.Visits;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Identity;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Api.Modules;

// Web Push sin carga útil. El navegador muestra un texto fijo, sin datos del taller.
public sealed class PendingPush(ISystemDbContext db, UserManager<AppUser> users, TimeProvider clock,
    IDataProtectionProvider protection, IConfiguration config, ILogger<PendingPush> logger)
{
    internal const string Provider = "PendingPush";
    /// <summary>Nombre del dispositivo de un superadministrador, que no pertenece a ninguna empresa.</summary>
    private const string Platform = "platform";
    private static string? Owner(ICurrentUser user, ITenantContext tenant) =>
        user.IsSupportSession ? null : tenant.CompanyId?.ToString("N") ?? (user.IsPlatformAdmin ? Platform : null);
    internal bool Configured => !string.IsNullOrWhiteSpace(config["Push:Key"]);
    private readonly IDataProtector protector = protection.CreateProtector(Provider);
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(10) };
    public sealed record Registration(string? Endpoint);
    private sealed record Device(string Endpoint, string[] Seen);

    internal static bool Allowed(Uri u) => u.Scheme == "https" && u.IsDefaultPort && u.UserInfo == "" && u.Fragment == "" &&
        u.AbsolutePath.Length > 1 && (u.Host is "fcm.googleapis.com" or "updates.push.services.mozilla.com" or "web.push.apple.com"
        || u.Host.EndsWith(".notify.windows.com", StringComparison.Ordinal));

    private ECDsa? SigningKey()
    {
        if (string.IsNullOrWhiteSpace(config["Push:Key"])) return null;
        var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(Convert.FromBase64String(config["Push:Key"]!), out _);
        return key;
    }

    private static string PublicKey(ECDsa key)
    {
        var q = key.ExportParameters(false).Q;
        return WebEncoders.Base64UrlEncode(new byte[] { 4 }.Concat(q.X!).Concat(q.Y!).ToArray());
    }

    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/push", (PendingPush push, ICurrentUser user, ITenantContext tenant) =>
        {
            if (Owner(user, tenant) == null) return Results.Forbid();
            using var key = push.SigningKey();
            return Results.Ok(new { key = key == null ? null : PublicKey(key) });
        });
        group.MapPost("/push", async (Registration input, PendingPush push, ICurrentUser current, ITenantContext tenant) =>
        {
            if (Owner(current, tenant) is not { } name || current.UserId is not { } id ||
                await push.Find(id) is not { } user) return Results.Forbid();
            if (input.Endpoint == null)
                return (await push.Remove(user, name)).Succeeded && await push.Remember(id, false) ? Results.NoContent() : Results.Conflict();
            using var key = push.SigningKey();
            if (key == null || input.Endpoint.Length > 2048 || !Uri.TryCreate(input.Endpoint, UriKind.Absolute, out var uri)
                || !Allowed(uri)) return Results.BadRequest();
            return (await push.Save(user, name, new Device(uri.AbsoluteUri, []))).Succeeded && await push.Remember(id, true) ? Results.NoContent() : Results.Conflict();
        });
    }

    internal static async Task<bool> HasDeviceAsync(UserManager<AppUser> users, AppUser user, Guid company) =>
        await users.GetAuthenticationTokenAsync(user, Provider, company.ToString("N")) is not null;

    /// <summary>El botón de la campana y Mi perfil muestran el mismo estado.</summary>
    private async Task<bool> Remember(Guid user, bool enabled)
    {
        if (await AlertPreferenceEndpoints.Find(db, user, CancellationToken.None) is not { } alerts || alerts.Push == enabled) return true;
        alerts.SetPush(enabled, clock.GetUtcNow());
        await db.SaveChangesAsync();
        return true;
    }

    /// <summary>Avisa en el dispositivo registrado, sin revisar pendientes (resumen del día).</summary>
    public Task<bool> NotifyAsync(Guid company, AppUser user, CancellationToken ct) => NotifyAsync(company.ToString("N"), user, ct);

    /// <summary>Lo mismo para los avisos de un superadministrador.</summary>
    public Task<bool> NotifyPlatformAsync(AppUser user, CancellationToken ct) => NotifyAsync(Platform, user, ct);

    private async Task<bool> NotifyAsync(string name, AppUser user, CancellationToken ct)
    {
        using var key = SigningKey();
        if (key == null || await users.GetAuthenticationTokenAsync(user, Provider, name) is not { } value) return false;
        try { return await Deliver(key, user, name, JsonSerializer.Deserialize<Device>(protector.Unprotect(value))!, ct); }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("No se pudo enviar Web Push ({Type})", ex.GetType().Name);
            return false;
        }
    }

    private async Task<bool> Deliver(ECDsa key, AppUser user, string name, Device device, CancellationToken ct)
    {
        var uri = new Uri(device.Endpoint);
        if (!Allowed(uri)) return false;
        using var request = CreateRequest(key, uri, clock.GetUtcNow());
        using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
        {
            await Remove(user, name);
            return false;
        }
        response.EnsureSuccessStatusCode();
        return true;
    }

    private Task<AppUser?> Find(Guid id) => users.FindByIdAsync(id.ToString());
    private Task<IdentityResult> Remove(AppUser user, string name) => users.RemoveAuthenticationTokenAsync(user, Provider, name);
    private Task<IdentityResult> Save(AppUser user, string name, Device value) =>
        users.SetAuthenticationTokenAsync(user, Provider, name, protector.Protect(JsonSerializer.Serialize(value)));

    [DisableConcurrentExecution(120)]
    public async Task RunAsync(CancellationToken ct)
    {
        using var key = SigningKey();
        if (key == null) return;
        var tokens = await ((NexoDbContext)db).Set<IdentityUserToken<Guid>>().AsNoTracking()
            .Where(t => t.LoginProvider == Provider && t.Name != Platform).ToListAsync(ct);
        foreach (var token in tokens)
        {
            try
            {
                var device = JsonSerializer.Deserialize<Device>(protector.Unprotect(token.Value!))!;
                var company = Guid.ParseExact(token.Name, "N");
                var member = await db.Memberships.AsNoTracking().SingleOrDefaultAsync(m => m.UserId == token.UserId &&
                    m.CompanyId == company && m.Status == MembershipStatus.Active, ct);
                if (member == null || await Find(token.UserId) is not { } user || await users.IsLockedOutAsync(user)) continue;
                var zone = await db.Companies.Where(c => c.Id == company && c.Status == CompanyStatus.Active)
                    .Select(c => c.TimeZone).SingleOrDefaultAsync(ct);
                if (zone == null || !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var tz)) continue;
                var now = clock.GetUtcNow();
                var local = TimeZoneInfo.ConvertTime(now, tz).DateTime;
                var options = ProfileNotificationEndpoints.Read(user);
                if (options.Quiet && TimeOnly.FromDateTime(local).IsBetween(
                    TimeOnly.ParseExact(options.Start, "HH:mm", CultureInfo.InvariantCulture),
                    TimeOnly.ParseExact(options.End, "HH:mm", CultureInfo.InvariantCulture))) continue;
                var list = await PendingReminders.Read(db, company, user.Id, member.Role, now, DateOnly.FromDateTime(local),
                    k => options.Channels.TryGetValue(k, out var ch) && ch.InApp, ct);
                list = await SupportNotices.AddAsync(list, db, company, user.Id, member.Role, now, tz, ct);
                var alerts = await AlertPreferenceEndpoints.Find(db, user.Id, ct);
                if (alerts is { Push: false }) continue;
                var topics = alerts?.ReadTopics();
                var active = list.Items.Where(i => topics == null || AlertRules.Topic(i) is not { } topic || topics[topic].Push && AlertRules.Notable(i))
                    .Select(i => i.Key).ToArray();
                if (active.Except(device.Seen).Any() && !await Deliver(key, user, token.Name, device, ct)) continue;
                if (!active.SequenceEqual(device.Seen)) await Save(user, token.Name, device with { Seen = active });
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("No se pudo enviar Web Push ({Type})", ex.GetType().Name);
            }
        }
    }

    internal static HttpRequestMessage CreateRequest(ECDsa key, Uri endpoint, DateTimeOffset now)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { aud = endpoint.GetLeftPart(UriPartial.Authority),
            exp = now.AddHours(1).ToUnixTimeSeconds(), sub = "mailto:soporte@nexogestion.app" });
        var data = "eyJ0eXAiOiJKV1QiLCJhbGciOiJFUzI1NiJ9." + WebEncoders.Base64UrlEncode(payload);
        var sig = key.SignData(System.Text.Encoding.ASCII.GetBytes(data), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.TryAddWithoutValidation("Authorization", $"vapid t={data}.{WebEncoders.Base64UrlEncode(sig)}, k={PublicKey(key)}");
        request.Headers.Add("TTL", "300");
        return request;
    }
}
