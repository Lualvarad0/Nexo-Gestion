using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nexo.Api.Common;
using Nexo.Api.Modules;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Infrastructure.Identity;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Api.Identity;

/// <summary>Preferencias de avisos: el paso 3 de la activación y Mi perfil → Notificaciones usan lo mismo.</summary>
internal static class AlertPreferenceEndpoints
{
    internal sealed record Form(bool Push, bool Email, bool WhatsApp, Dictionary<string, AlertTopic>? Topics, string? EmailAddress);
    internal sealed record Confirmation(string? Token);

    internal sealed record View(bool Saved, bool Push, bool Email, bool WhatsApp, IReadOnlyDictionary<string, AlertTopic> Topics,
        IReadOnlyDictionary<string, AlertTopic> Suggested, string EmailAddress, string LoginEmail, string? PendingEmail, bool WhatsAppConnected, bool PhoneVerified);

    public static void MapAlertPreferences(this RouteGroupBuilder profile)
    {
        profile.MapGet("/avisos", async (UserManager<AppUser> users, ICurrentUser current, ITenantContext tenant, ISystemDbContext db, Evolution evolution, CancellationToken ct) =>
        {
            if (await Person(users, current, tenant) is not { } person) return Results.Forbid();
            var row = await Find(db, person.User.Id, ct);
            return Results.Ok(Read(person.User, person.Role, row, await ConnectedAsync(evolution, person.Company, ct),
                await PendingPush.HasDeviceAsync(users, person.User, person.Company)));
        });
        profile.MapPut("/avisos", Save);
        profile.MapPost("/avisos/reenviar", async (UserManager<AppUser> users, ICurrentUser current, ITenantContext tenant, ISystemDbContext db, ISecureTokens tokens,
            IAppLinks links, IEmailSender sender, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Person(users, current, tenant) is not { } person) return Results.Forbid();
            if (await Find(db, person.User.Id, ct) is not { PendingEmail: { } pending } row) return Results.NoContent();
            if (!row.CanRequestEmail(clock.GetUtcNow())) return Wait();
            await RequestAsync(row, pending, person.User, db, tokens, links, sender, clock, ct);
            return Results.NoContent();
        }).RequireRateLimiting(AuthEndpoints.ActivationRateLimit);
    }

    /// <summary>El enlace se abre desde el otro buzón, quizá en un navegador sin sesión.</summary>
    public static void MapAlertEmailConfirmation(this RouteGroupBuilder auth) =>
        auth.MapPost("/alert-email/confirm", async (Confirmation body, ISystemDbContext db, ISecureTokens tokens, TimeProvider clock, CancellationToken ct) =>
        {
            var hash = tokens.Hash(body.Token?.Trim() ?? "");
            var row = await Rows(db).FirstOrDefaultAsync(p => p.PendingEmailHash == hash, ct);
            if (row is null || !row.ConfirmEmail(clock.GetUtcNow()))
                return Error.Validation("alerts.confirmation", "Este enlace ya se usó o venció. Pide otro desde Mi perfil → Notificaciones.").ToProblem();
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { email = row.AlertEmail });
        }).AllowAnonymous().RequireRateLimiting(AuthEndpoints.ActivationRateLimit);

    internal static DbSet<UserAlertPreferences> Rows(ISystemDbContext db) => ((NexoDbContext)db).AlertPreferences;

    internal static Task<UserAlertPreferences?> Find(ISystemDbContext db, Guid user, CancellationToken ct) => Rows(db).FirstOrDefaultAsync(p => p.UserId == user, ct);

    private static async Task<IResult> Save(Form form, UserManager<AppUser> users, ICurrentUser current, ITenantContext tenant, ISystemDbContext db, Evolution evolution,
        IEmailDomainVerifier domains, ISecureTokens tokens, IAppLinks links, IEmailSender sender, TimeProvider clock, CancellationToken ct)
    {
        if (await Person(users, current, tenant) is not { } person) return Results.Forbid();
        var (user, role, company) = person;
        if (form.Topics is null || form.Topics.Any(t => t.Value is null || !AlertTopics.All.Contains(t.Key)))
            return Error.Validation("alerts.topics", "Hay un tipo de aviso que no existe.").ToProblem();
        var now = clock.GetUtcNow();
        var row = await Find(db, user.Id, ct);
        var connected = await ConnectedAsync(evolution, company, ct);
        if (form.WhatsApp && row is not { WhatsApp: true } && !connected)
            return Error.Validation("alerts.whatsapp", "Conecta WhatsApp en Configuración antes de activar este canal.").ToProblem();

        var email = EmailRules.Normalize(form.EmailAddress).ToLowerInvariant();
        var usesLogin = email.Length == 0 || email.Equals(user.Email, StringComparison.OrdinalIgnoreCase);
        var request = !usesLogin && email != row?.AlertEmail && email != row?.PendingEmail;
        if (request)
        {
            var status = EmailRules.IsWellFormed(email) ? await domains.CheckAsync(email, ct) : EmailDomainStatus.Malformed;
            if (EmailRules.Message(status, email) is { } message)
                return (Error.Validation("alerts.email", message) with { Details = new Dictionary<string, string[]> { ["emailAddress"] = [message] } }).ToProblem();
            if (row is not null && !row.CanRequestEmail(now)) return Wait();
        }

        // Lo que su rol no ve conserva el valor anterior.
        var topics = new Dictionary<string, AlertTopic>(row?.ReadTopics() ?? AlertTopics.Suggested);
        foreach (var (key, topic) in form.Topics)
            if (AlertTopics.Visible(key, role)) topics[key] = topic;
        if (row is null) Rows(db).Add(row = UserAlertPreferences.Create(user.Id));
        row.Change(form.Push, form.Email, form.WhatsApp, topics, now);
        if (usesLogin) row.UseLoginEmail();
        else if (email == row.AlertEmail) row.ClearPending();
        if (request) await RequestAsync(row, email, user, db, tokens, links, sender, clock, ct);
        else await db.SaveChangesAsync(ct);
        return Results.Ok(Read(user, role, row, connected, form.Push));
    }

    private static async Task RequestAsync(UserAlertPreferences row, string email, AppUser user, ISystemDbContext db, ISecureTokens tokens, IAppLinks links,
        IEmailSender sender, TimeProvider clock, CancellationToken ct)
    {
        var (token, hash) = tokens.Generate();
        row.RequestEmail(email, hash, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        await sender.SendAsync(new EmailMessage(email, "Confirma este correo para recibir avisos de Nexo Gestión", "Confirma tu correo para los avisos",
            [$"{user.FullName} pidió recibir aquí los avisos de Nexo Gestión.", "Hasta que lo confirmes no enviaremos nada más a esta dirección."])
        {
            ActionText = "Confirmar este correo", ActionUrl = links.Page("/confirmar-correo/" + Uri.EscapeDataString(token)),
            Note = "El enlace vence en 48 horas. Si no conoces a esta persona, ignora este mensaje.",
        }, ct);
    }

    private static IResult Wait() => Error.Validation("alerts.wait", "Acabamos de enviar un enlace. Espera un minuto antes de pedir otro.").ToProblem();

    private static async Task<(AppUser User, CompanyRole Role, Guid Company)?> Person(UserManager<AppUser> users, ICurrentUser current, ITenantContext tenant) =>
        !current.IsSupportSession && current.Role is { } role && tenant.CompanyId is { } company && current.UserId is { } id &&
        await users.FindByIdAsync(id.ToString()) is { } user ? (user, role, company) : null;

    /// <summary>Si el servicio de WhatsApp no responde enseguida se da por no conectado: no debe frenar esta pantalla.</summary>
    internal static async Task<bool> ConnectedAsync(Evolution evolution, Guid company, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try { return (await evolution.State(company, "state", timeout.Token)).Connected; }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException) { return false; }
    }

    private static View Read(AppUser user, CompanyRole role, UserAlertPreferences? row, bool connected, bool device)
    {
        Dictionary<string, AlertTopic> Filter(IReadOnlyDictionary<string, AlertTopic> topics) =>
            topics.Where(t => AlertTopics.Visible(t.Key, role)).ToDictionary(t => t.Key, t => t.Value);
        var login = user.Email ?? "";
        if (row is not null)
            return new(true, row.Push, row.Email, row.WhatsApp, Filter(row.ReadTopics()), Filter(AlertTopics.Suggested), row.AlertEmail ?? login, login,
                row.PendingEmail, connected, user.PhoneNumberConfirmed);
        // Quien nunca guardó ve cómo le llegan hoy los avisos, no la propuesta.
        var channels = ProfileNotificationEndpoints.Read(user).Channels;
        var today = AlertTopics.All.ToDictionary(key => key, key => key switch
        {
            AlertTopics.Digest => new AlertTopic(false, channels.TryGetValue("summary", out var summary) && summary.Email),
            AlertTopics.Billing => new AlertTopic(device, true),
            _ => new AlertTopic(device, false),
        });
        return new(false, device, true, false, Filter(today), Filter(AlertTopics.Suggested), login, login, null, connected, user.PhoneNumberConfirmed);
    }
}

/// <summary>Relaciona los pendientes de la campana con los tipos de aviso.</summary>
internal static class AlertRules
{
    /// <summary>El cupo del plan solo se avisa fuera de Nexo desde el 80 %.</summary>
    private const int NearLimit = 80;

    public static string? Topic(Nexo.Application.Visits.PendingItem item) => item.Kind switch
    {
        "stock" => AlertTopics.LowStock,
        "plan" => AlertTopics.Billing,
        "order" when item.Decision is not null => AlertTopics.Decisions,
        "order" when item.Overdue => AlertTopics.LateOrders,
        _ => null,
    };

    /// <summary>¿Vale la pena interrumpir con este pendiente?</summary>
    public static bool Notable(Nexo.Application.Visits.PendingItem item)
    {
        if (item.Kind != "plan") return true;
        var usage = item.Version.Split('/');
        return usage.Length == 2 && int.Parse(usage[0], CultureInfo.InvariantCulture) * 100 >= int.Parse(usage[1], CultureInfo.InvariantCulture) * NearLimit;
    }
}
