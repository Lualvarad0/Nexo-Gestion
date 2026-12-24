using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Api.Identity;

internal sealed record DashboardLayout(IReadOnlyList<string>? Order, IReadOnlyList<string>? Hidden, IReadOnlyDictionary<string, int>? Widths);

/// <summary>Guarda cómo ordenó cada persona sus tableros. Solo lee y escribe la disposición de quien llama.</summary>
internal static class DashboardLayoutEndpoints
{
    /// <summary>Bloques de cada tablero y anchos permitidos, en columnas de 12 (4 = S, 6 = M, 8 = L, 12 = XL).</summary>
    private static readonly Dictionary<string, Dictionary<string, int[]>> Panels = new()
    {
        ["soporte"] = new() { ["kpi"]=[12], ["board"]=[12], ["need"]=[4,6], ["typ"]=[4,6], ["acc"]=[4,8,12] },
        ["auditoria"] = new()
        {
            ["kpi"] = [12], ["integ"] = [4, 6], ["days"] = [6, 8, 12], ["cats"] = [4, 6],
            ["who"] = [4, 6], ["sec"] = [4, 6], ["sup"] = [8, 12], ["log"] = [12],
        },
        ["plataforma"] = new()
        {
            ["kpi"] = [12], ["att"] = [4, 6, 8, 12], ["sys"] = [4, 6], ["mrr"] = [6, 8, 12], ["plan"] = [4, 6],
            ["act"] = [4, 6, 8], ["heat"] = [6, 8, 12], ["fun"] = [4, 6, 8, 12], ["sop"] = [4, 6], ["aud"] = [4, 6],
        },
    };

    public static void MapDashboardLayouts(this RouteGroupBuilder group)
    {
        group.MapGet("/tableros/{panel}", async (string panel, ICurrentUser user, ISystemDbContext db, CancellationToken ct) =>
        {
            if (!Panels.ContainsKey(panel)) return Unknown();
            var saved = await Layouts(db).AsNoTracking().FirstOrDefaultAsync(l => l.UserId == user.UserId && l.Panel == panel, ct);
            return Results.Ok(saved is null ? new DashboardLayout([], [], new Dictionary<string, int>())
                : JsonSerializer.Deserialize<DashboardLayout>(saved.Layout, JsonSerializerOptions.Web));
        });
        group.MapPut("/tableros/{panel}", async (string panel, DashboardLayout layout, ICurrentUser user, ISystemDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (!Panels.TryGetValue(panel, out var blocks)) return Unknown();
            if (user.UserId is not { } userId) return Results.Unauthorized();
            var (order, hidden, widths) = (layout.Order ?? [], layout.Hidden ?? [], layout.Widths ?? new Dictionary<string, int>());
            if (order.Distinct().Count() != order.Count || hidden.Distinct().Count() != hidden.Count || order.Concat(hidden).Any(b => !blocks.ContainsKey(b)) ||
                widths.Any(w => !blocks.TryGetValue(w.Key, out var allowed) || !allowed.Contains(w.Value)))
                return Error.Validation("tablero.disposicion", "La disposición contiene un bloque o un ancho que no existe.").ToProblem();
            var json = JsonSerializer.Serialize(new DashboardLayout(order, hidden, widths), JsonSerializerOptions.Web);
            var saved = await Layouts(db).FirstOrDefaultAsync(l => l.UserId == userId && l.Panel == panel, ct);
            if (saved is null) Layouts(db).Add(UserDashboardLayout.Create(userId, panel, json, clock.GetUtcNow()));
            else saved.Change(json, clock.GetUtcNow());
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        group.MapDelete("/tableros/{panel}", async (string panel, ICurrentUser user, ISystemDbContext db, CancellationToken ct) =>
        {
            if (!Panels.ContainsKey(panel)) return Unknown();
            await Layouts(db).Where(l => l.UserId == user.UserId && l.Panel == panel).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        });
    }

    private static DbSet<UserDashboardLayout> Layouts(ISystemDbContext db) => ((NexoDbContext)db).DashboardLayouts;

    private static IResult Unknown() => Error.NotFound("tablero.no_existe", "Ese tablero no existe.").ToProblem();
}
