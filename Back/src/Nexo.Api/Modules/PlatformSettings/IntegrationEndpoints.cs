using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Nexo.Api.Modules.PlatformSettings;

internal sealed record WhatsAppState(string State, string Text, int Connected, int Total);

/// <summary>Estado en vivo de los servicios que comparten todas las empresas.</summary>
internal static class IntegrationEndpoints
{
    private const string CacheKey = "platform-settings-whatsapp";

    public static void Map(RouteGroupBuilder settings) =>
        settings.MapGet("/integrations", async (Evolution evolution, IMemoryCache cache, NexoSystem system, PendingPush push, CancellationToken ct) =>
        {
            cache.Remove(CacheKey);
            return Results.Ok(new
            {
                WhatsApp = await WhatsAppAsync(evolution, cache, ct),
                Push = new { push.Configured, Subscriptions = await system.Db.Set<IdentityUserToken<Guid>>().CountAsync(t => t.LoginProvider == PendingPush.Provider, ct) },
            });
        });

    /// <summary>Se guarda un minuto: la portada no debe esperar a un servidor caído cada vez que se abre.</summary>
    public static async Task<WhatsAppState> WhatsAppAsync(Evolution evolution, IMemoryCache cache, CancellationToken ct)
    {
        if (cache.TryGetValue(CacheKey, out WhatsAppState? known)) return known!;
        var state = await ReadAsync(evolution, ct);
        return cache.Set(CacheKey, state, TimeSpan.FromMinutes(1));
    }

    private static async Task<WhatsAppState> ReadAsync(Evolution evolution, CancellationToken ct)
    {
        if (evolution.Key.Length == 0) return new("off", "Sin configurar", 0, 0);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            if (await evolution.Request(HttpMethod.Get, "instance/fetchInstances", null, timeout.Token) is not JsonArray list) return new("down", "Respuesta inesperada", 0, 0);
            var connected = list.Count(i => i?["connectionStatus"]?.ToString() == "open");
            return new("ok", "Activo", connected, list.Count);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden) { return new("down", "Clave rechazada", 0, 0); }
        catch (Exception) when (!ct.IsCancellationRequested) { return new("down", "Sin respuesta", 0, 0); }
    }

    /// <summary>
    /// Los avisos que Evolution manda a Nexo van firmados con la clave. Si cambia, hay que volver a darla a los números ya vinculados
    /// o dejarían de registrarse sus mensajes.
    /// </summary>
    public static async Task RefreshWebhooksAsync(IServiceProvider services)
    {
        services.GetRequiredService<IMemoryCache>().Remove(CacheKey);
        await using var scope = services.CreateAsyncScope();
        var evolution = scope.ServiceProvider.GetRequiredService<Evolution>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        try
        {
            if (evolution.Key.Length == 0 || await evolution.Request(HttpMethod.Get, "instance/fetchInstances", null, timeout.Token) is not JsonArray list) return;
            foreach (var name in list.Select(i => i?["name"]?.ToString()))
                if (name?.StartsWith("nexo-", StringComparison.Ordinal) == true && Guid.TryParseExact(name[5..], "N", out var company))
                    await evolution.Configure(company, timeout.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            scope.ServiceProvider.GetRequiredService<ILogger<Evolution>>().LogWarning("No se pudo actualizar la clave en los números de WhatsApp ({Type})", ex.GetType().Name);
        }
    }
}
