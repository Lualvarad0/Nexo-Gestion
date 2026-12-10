using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nexo.Infrastructure.Persistence;
using Nexo.Infrastructure.Services;

namespace Nexo.Api.Modules;

internal sealed record PlatformSystemService(string Name, string Status, string Metric);

internal static class PlatformSystemEndpoints
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

    public static void MapPlatformSystem(this RouteGroupBuilder platform)
    {
        platform.MapGet("/status", async (NexoDbContext db, IConfiguration configuration, IMemoryCache cache, TimeProvider clock, CancellationToken ct) =>
        {
            var errorsSince = clock.GetUtcNow().AddHours(-24);
            var services = await cache.GetOrCreateAsync("platform-system-status", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CacheDuration;
                var result = new List<PlatformSystemService>
                {
                    new("API", "ok", "En línea"),
                };

                var timer = Stopwatch.StartNew();
                try
                {
                    await db.Database.ExecuteSqlRawAsync("SELECT 1", ct);
                    timer.Stop();
                    result.Add(new("Base de datos", timer.ElapsedMilliseconds > 500 ? "degradado" : "ok", $"SELECT 1 · {timer.ElapsedMilliseconds} ms"));
                }
                catch
                {
                    result.Add(new("Base de datos", "caído", "Sin conexión"));
                }

                var mail = configuration.GetSection(EmailOptions.Section);
                var mailReady = string.Equals(mail["Mode"], "Smtp", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(mail["Host"])
                    && !string.IsNullOrWhiteSpace(mail["FromAddress"]);
                result.Add(new("Correo", mailReady ? "ok" : "degradado", mailReady ? $"SMTP · {mail["Host"]}" : "SMTP sin configurar"));

                var whatsappReady = configuration.AsEnumerable().Any(pair =>
                    pair.Key.StartsWith("WhatsApp:", StringComparison.OrdinalIgnoreCase)
                    && pair.Key.EndsWith(":AccessToken", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(pair.Value));
                result.Add(new("WhatsApp", whatsappReady ? "ok" : "degradado", whatsappReady ? "Integración configurada" : "Sin integración configurada"));

                var jobsEnabled = configuration.GetValue("Hangfire:Enabled", true);
                result.Add(new("Tareas programadas", jobsEnabled ? "ok" : "degradado", jobsEnabled ? "Hangfire activo" : "Hangfire deshabilitado"));
                result.Add(new("Tiempo real", "ok", $"SignalR disponible · {SupportHub.ActiveConnections} conexiones"));
                var errorCount = await db.ServerErrors.CountAsync(error => error.OccurredAt >= errorsSince, ct);
                result.Add(new("Errores 24 h", errorCount == 0 ? "ok" : "degradado", $"{errorCount} errores"));
                return result;
            });

            return Results.Ok(services);
        });
    }
}
