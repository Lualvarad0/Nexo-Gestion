using Microsoft.EntityFrameworkCore;
using Nexo.Domain.Service;
using System.Net;
using System.Text.Json.Nodes;
using Nexo.Application.Common;
using Nexo.Api.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;
using Nexo.Domain.Identity;

internal sealed record ConnectionInfo(bool Connected, string? Phone = null, string? Qr = null);

internal sealed class Evolution(HttpClient client, IConfiguration config, ICompanyModuleCache plan, Nexo.Application.Platform.IPlatformSettings settings)
{
    /// <summary>La dirección guardada desde Nexo o, si no hay, la del servidor. Se fija antes de la primera petición de esta instancia.</summary>
    private readonly HttpClient client = At(client, settings.Read<Nexo.Application.Platform.IntegrationSettings>().EvolutionUrl);
    private static HttpClient At(HttpClient client, string url) { client.BaseAddress = new Uri(url); return client; }

    internal static string Name(Guid id) => $"nexo-{id:N}";
    internal string Key => settings.Secret<Nexo.Application.Platform.IntegrationSettings>() ?? config["Evolution:Key"] ?? "";

    internal async Task<JsonNode?> Request(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add("apikey", Key);
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound && method == HttpMethod.Get) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonNode>(ct);
    }

    public async Task Configure(Guid id, CancellationToken ct)
    {
        var name = Name(id);
        await Request(HttpMethod.Post, "webhook/set/" + name, new
        {
            webhook = new
            {
                enabled = true, url = "http://api:8080/api/evolution/events",
                headers = new Dictionary<string,string> { ["X-Nexo-Key"] = OrderWebhook.Secret(Key, name) },
                byEvents = false, base64 = false, events = new[] { "MESSAGES_UPSERT", "MESSAGES_UPDATE", "CONNECTION_UPDATE" }
            }
        }, ct);
    }

    public async Task<ConnectionInfo> State(Guid company, string action, CancellationToken ct)
    {
        if (Key.Length == 0) return new(false);
        // Sin WhatsApp en el plan se comporta como desconectado: los avisos siguen por wa.me. Desvincular siempre se puede.
        if (action != "disconnect" && !await plan.IncludesAsync(company, PlanModule.WhatsApp, ct)) return new(false);
        var name = Name(company);
        var instances = await Request(HttpMethod.Get, "instance/fetchInstances?instanceName=" + name, null, ct);
        var instance = instances?.AsArray().FirstOrDefault(i => i?["name"]?.ToString() == name);
        if (action == "disconnect")
        {
            if (instance != null)
            {
                if (instance["connectionStatus"]?.ToString() == "open")
                    await Request(HttpMethod.Delete, "instance/logout/" + name, null, ct);
                await Request(HttpMethod.Delete, "instance/delete/" + name, null, ct);
            }
            return new(false);
        }
        if (instance?["connectionStatus"]?.ToString() == "open")
            return new(true, instance["ownerJid"]?.ToString().Split('@')[0].Split(':')[0]);
        if (action != "connect") return new(false);
        if (instance == null)
            await Request(HttpMethod.Post, "instance/create", new
            {
                instanceName = name, integration = "WHATSAPP-BAILEYS", qrcode = false,
                groupsIgnore = true, syncFullHistory = false, readMessages = false, readStatus = false
            }, ct);
        await Configure(company, ct);
        var result = await Request(HttpMethod.Get, "instance/connect/" + name, null, ct);
        return new(false, null, result?["base64"]?.ToString());
    }

    internal static bool Admin(ICurrentUser user) => !user.IsSupportSession &&
        user.Role is CompanyRole.CompanyOwner or CompanyRole.CompanyAdmin;

    public static void Map(RouteGroupBuilder api)
    {
        api.MapPost("/whatsapp/templates", async (Dictionary<string,string>? body, IAppDbContext db,
            ITenantContext tenant, ICurrentUser user, CancellationToken ct) =>
        {
            if (!Admin(user) || tenant.CompanyId is not { } id) return Results.Forbid();
            var company = await db.Companies.SingleAsync(c => c.Id == id, ct);
            var prefs = company.ReadTechnicalPreferences();
            if (body is { Count: > 0 })
            {
                if (!OrderMessages.Valid(body)) return Results.BadRequest();
                company.SetTechnicalPreferences(prefs with { OrderTemplates = body });
                await db.SaveChangesAsync(ct);
                return Results.Ok(body);
            }
            return Results.Ok(OrderMessages.Defaults.ToDictionary(x => x.Key, x => prefs.OrderTemplates?.GetValueOrDefault(x.Key) ?? x.Value));
        }).RequireAuthorization();

        api.MapPost("/whatsapp/{action}", async (string action, Evolution evo, ICompanyModuleCache plan, ITenantContext tenant,
            ICurrentUser user, HttpContext context, CancellationToken ct) =>
        {
            if (tenant.CompanyId is not { } id || !Admin(user)) return Results.Forbid();
            if (action is not ("state" or "connect" or "disconnect")) return Results.NotFound();
            context.Response.Headers.CacheControl = "no-store";
            if (action == "connect" && !await plan.IncludesAsync(id, PlanModule.WhatsApp, ct))
                return Error.Forbidden("plan.whatsapp", "Tu plan no incluye WhatsApp automático. Mejora tu plan en Configuración para conectarlo.").ToProblem();
            try { return Results.Ok(await evo.State(id, action, ct)); }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            { return Results.Problem("No se pudo consultar la conexión de WhatsApp.", statusCode: 503); }
        }).RequireAuthorization();
    }
}
