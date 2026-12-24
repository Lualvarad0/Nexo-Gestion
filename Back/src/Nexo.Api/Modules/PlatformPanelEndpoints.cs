using Microsoft.EntityFrameworkCore;
using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Infrastructure.Identity;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Api.Modules;

internal sealed record PanelService(string Id, string Name, string State);

internal sealed record PanelSystem(int Working, int Warning, int Down, DateTimeOffset? SampledAt, IReadOnlyList<PanelService> Issues);

internal sealed record PanelResponse(PlatformPanel Panel, IReadOnlyList<PlatformAttentionItem> Attention, PanelSystem System);

internal static class PlatformPanelEndpoints
{
    /// <summary>Las muestras se guardan cada cinco minutos: una más vieja que esto ya no describe el estado actual.</summary>
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(15);

    public static void MapPlatformPanel(this WebApplication app) =>
        app.MapGet("/api/plataforma/panel", async (string? rango, DateOnly? desde, DateOnly? hasta, IHandler<GetPlatformPanelQuery, PlatformPanel> handler,
            ISystemDbContext db, Nexo.Application.Emails.ITemplateMailer mailer, TimeProvider clock, CancellationToken ct) =>
        {
            var panel = await handler.Handle(new GetPlatformPanelQuery(rango, desde, hasta), ct);
            if (panel.IsFailure) return panel.Error!.ToProblem();
            return Results.Ok(new PanelResponse(panel.Value, await PlatformAttentionEndpoints.ReadAsync(db, mailer, clock, ct), await SystemAsync((NexoDbContext)db, clock, ct)));
        }).WithTags("Plataforma").RequireAuthorization(NexoPolicies.PlatformAdmin);

    /// <summary>Resume la última muestra guardada por «Estado del sistema», sin volver a consultar los servicios.</summary>
    private static async Task<PanelSystem> SystemAsync(NexoDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var since = clock.GetUtcNow() - Fresh;
        var ids = HealthMonitor.Names.Keys.ToList();
        var rows = db.Set<SystemHealthSnapshot>().AsNoTracking().Where(s => s.At >= since && ids.Contains(s.Service));
        var last = await rows.MaxAsync(s => (DateTimeOffset?)s.At, ct);
        var sample = last is null ? [] : await rows.Where(s => s.At == last).ToListAsync(ct);
        return new PanelSystem(sample.Count(s => s.State == "Operativo"), sample.Count(s => s.State == "Aviso"), sample.Count(s => s.State == "Caído"), last,
            [.. sample.Where(s => s.State != "Operativo").OrderByDescending(s => s.State == "Caído").ThenBy(s => s.Service)
                .Select(s => new PanelService(s.Service, HealthMonitor.Names[s.Service], s.State))]);
    }
}
