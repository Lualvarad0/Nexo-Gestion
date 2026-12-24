using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Identity;
using Nexo.Infrastructure.Persistence;
using Nexo.Infrastructure.Services;

namespace Nexo.Api.Modules.PlatformSettings;

/// <summary>Configuración de la plataforma: leer y guardar los apartados que se cambian desde Nexo.</summary>
internal static class SettingsEndpoints
{
    internal sealed record SaveInput(int Version, JsonElement Data, string? Secret, string? Password);
    internal sealed record ResetInput(string? Password);
    /// <param name="SecretHint">Solo los últimos caracteres. La clave completa nunca sale del servidor.</param>
    internal sealed record SectionView(string Section, bool Saved, int Version, DateTimeOffset? UpdatedAt, string? UpdatedBy, object Data, bool HasSecret, string? SecretHint);

    public static void MapPlatformSettings(this RouteGroupBuilder platform)
    {
        var g = platform.MapGroup("/settings");
        g.MapBackupState();
        MailEndpoints.Map(g);
        IntegrationEndpoints.Map(g);
        ServerEndpoints.Map(g);
        g.MapGet("/values/{section}", async (string section, NexoSystem system, PlatformSettingsStore store, MailServer mail, IConfiguration config, CancellationToken ct) =>
            Find(section) is { } rules ? Results.Ok(await ViewAsync(rules, system, store, mail, config, ct)) : NotFound());
        g.MapPut("/values/{section}", Save);
        // Solo el correo y las integraciones tienen un respaldo en el servidor al que volver.
        g.MapPost("/values/{section}/reset", Reset);
    }

    public static SettingsSection? Find(string key) => SettingsRules.All.FirstOrDefault(s => s.Key == key);

    private static IResult NotFound() => Error.NotFound("settings.not_found", "No encontramos ese apartado.").ToProblem();

    public static async Task<SectionView> ViewAsync(SettingsSection rules, NexoSystem system, PlatformSettingsStore store, MailServer mail, IConfiguration config, CancellationToken ct)
    {
        if (rules.Personal)
        {
            var id = system.User.UserId;
            var mine = await system.Db.PlatformUserSettings.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == id && s.Section == rules.Key, ct);
            var data = mine is null ? rules.Defaults(mail) : rules.Parse(mine.Data)!;
            return new(rules.Key, mine is not null, mine?.Version ?? 0, mine?.UpdatedAt, null, data is PlatformAlertSettings alerts ? alerts.Complete() : data, false, null);
        }
        var row = await system.Db.PlatformSections.AsNoTracking().FirstOrDefaultAsync(s => s.Section == rules.Key, ct);
        var secret = rules.SecretName is null ? null : CurrentSecret(rules, store, mail, config);
        return new(rules.Key, row is not null, row?.Version ?? 0, row?.UpdatedAt, row?.UpdatedBy, row is null ? Defaults(rules, mail, system) : rules.Parse(row.Data)!,
            secret is { Length: > 0 }, Hint(secret));
    }

    private static object Defaults(SettingsSection rules, MailServer mail, NexoSystem system) =>
        rules.Defaults(mail) is GeneralSettings general ? general with { SupportEmail = system.Links.SupportEmail } : rules.Defaults(mail);

    private static string? CurrentSecret(SettingsSection rules, PlatformSettingsStore store, MailServer mail, IConfiguration config) => rules.Key == MailSettings.Section
        ? mail.Current.Password : store.Secret<IntegrationSettings>() ?? config["Evolution:Key"];

    /// <summary>Con menos de 12 caracteres, mostrar cuatro ya sería mostrar demasiado.</summary>
    internal static string? Hint(string? secret) => string.IsNullOrEmpty(secret) ? null : secret.Length < 12 ? "••••••••" : "••••••••" + secret[^4..];

    private static async Task<IResult> Save(string section, SaveInput input, HttpContext http, NexoSystem system, PlatformSettingsStore store, MailServer mail,
        PasswordConfirmation password, IConfiguration config, CancellationToken ct)
    {
        if (Find(section) is not { } rules) return NotFound();
        if (await password.CheckAsync(input.Password, ct) is { } wrong) return wrong.ToProblem();

        object? value;
        try { value = rules.Parse(input.Data.GetRawText()); }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { value = null; }
        if (value is null) return Error.Validation("settings.invalid", "Revisa los datos marcados.").ToProblem();

        var db = system.Db;
        var before = await ViewAsync(rules, system, store, mail, config, ct);
        if (before.Version != input.Version) return Stale(before.UpdatedBy);
        var errors = new Dictionary<string, string[]>();
        value = rules.Check(value, before.Data, new(DateRules.Today(system.Clock), http.Connection.RemoteIpAddress, system.Links), errors);

        var typed = rules.SecretName is null || string.IsNullOrWhiteSpace(input.Secret) ? null : input.Secret.Trim();
        if (typed?.Length > 500) errors.TryAdd("secret", ["La clave admite hasta 500 caracteres."]);
        var current = rules.SecretName is null ? null : CurrentSecret(rules, store, mail, config);
        var needsSecret = value is not MailSettings { UserName: "" };
        var secret = !needsSecret ? null : typed ?? (rules.SecretStillFits(before.Data, value) ? current : null);
        if (rules.SecretName is not null && needsSecret && string.IsNullOrEmpty(secret))
            errors.TryAdd("secret", [string.IsNullOrEmpty(current) ? "Escribe la clave." : "Cambiaste el servidor o el usuario: escribe la clave otra vez."]);
        if (errors.Count > 0) return (Error.Validation("settings.invalid", errors.Values.First()[0]) with { Details = errors }).ToProblem();

        var changes = rules.Changes(before.Data, value).ToList();
        if (rules.SecretName is { } secretName && secret != current)
            changes.Add(new(secretName, string.IsNullOrEmpty(current) ? null : AuditSecrets.Hidden, string.IsNullOrEmpty(secret) ? null : AuditSecrets.Hidden));
        if (changes.Count == 0 && before.Saved) return Results.Ok(before);

        var now = system.Clock.GetUtcNow();
        var data = JsonSerializer.Serialize(value, value.GetType(), PlatformSettingsStore.Json);
        if (rules.Personal)
        {
            var id = system.User.UserId!.Value;
            var mine = await db.PlatformUserSettings.FirstOrDefaultAsync(s => s.UserId == id && s.Section == section, ct);
            if (mine is null) db.PlatformUserSettings.Add(mine = PlatformUserSetting.Create(id, section));
            mine.Change(data, now);
        }
        else
        {
            var row = await db.PlatformSections.FirstOrDefaultAsync(s => s.Section == section, ct);
            if (row is null) db.PlatformSections.Add(row = PlatformSection.Create(section));
            row.Change(data, string.IsNullOrEmpty(secret) ? null : store.Protect(section, secret), system.User.Name, now);
        }
        Audit(system, rules, "settings.saved", before.Saved || rules.Personal
            ? $"Cambió «{rules.Name}»: {string.Join(", ", changes.Select(c => c.Field))}." : $"Guardó «{rules.Name}» por primera vez; desde ahora rige lo guardado en Nexo.", changes);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            return Stale(null);
        }
        store.Reload();
        if (section == IntegrationSettings.Section) await IntegrationEndpoints.RefreshWebhooksAsync(http.RequestServices);
        return Results.Ok(await ViewAsync(rules, system, store, mail, config, ct));
    }

    private static async Task<IResult> Reset(string section, ResetInput input, HttpContext http, NexoSystem system, PlatformSettingsStore store, MailServer mail,
        PasswordConfirmation password, IConfiguration config, CancellationToken ct)
    {
        if (Find(section) is not { SecretName: { } secretName } rules) return NotFound();
        if (await password.CheckAsync(input.Password, ct) is { } wrong) return wrong.ToProblem();
        var before = await ViewAsync(rules, system, store, mail, config, ct);
        if (await system.Db.PlatformSections.FirstOrDefaultAsync(s => s.Section == section, ct) is { } row)
        {
            system.Db.PlatformSections.Remove(row);
            Audit(system, rules, "settings.reset", $"Volvió a usar los valores del servidor en «{rules.Name}».",
                [.. rules.Changes(before.Data, rules.Defaults(mail)), new(secretName, before.HasSecret ? AuditSecrets.Hidden : null, AuditSecrets.Hidden)]);
            await system.Db.SaveChangesAsync(ct);
            store.Reload();
            if (section == IntegrationSettings.Section) await IntegrationEndpoints.RefreshWebhooksAsync(http.RequestServices);
        }
        return Results.Ok(await ViewAsync(rules, system, store, mail, config, ct));
    }

    public static void Audit(NexoSystem system, SettingsSection rules, string action, string text, IReadOnlyList<AuditChange> changes) =>
        system.Db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, rules.Key == SecuritySettings.Section ? AuditCategory.Security : AuditCategory.Administrative, null, system.Clock.GetUtcNow(),
            system.User.UserId, system.User.Name, action, text, "PlatformSection", rules.Key, detail: new AuditDetail { Object = rules.Name, Changes = changes, Sensitive = !rules.Personal }));

    private static IResult Stale(string? by) => Error.Conflict("settings.stale",
        $"{by ?? "Otra persona"} guardó este apartado mientras lo editabas. Vuelve a cargarlo para ver los valores actuales.").ToProblem();
}
