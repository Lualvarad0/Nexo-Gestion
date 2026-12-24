using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Api.Modules;

/// <summary>
/// Tarjeta «Primeros pasos»: la del propietario y una corta, según el rol, para cada colaborador. Cada tarea se da por hecha al
/// cumplirse, sin marcarla a mano.
/// </summary>
internal static class FirstSteps
{
    internal sealed record Step(string Key, string Title, string Detail, bool Done, int Minutes, string Action, string Link);
    internal sealed record Visibility(bool Hidden);

    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/steps", Read);
        group.MapPut("/steps", async (Visibility body, NexoDbContext db, ICurrentUser user, TimeProvider clock, CancellationToken ct) =>
        {
            if (!OnboardingEndpoints.IsOwner(user))
            {
                if (user.IsSupportSession || await MemberAsync(db, user, ct) is not { } member) return Results.NoContent();
                member.HideFirstSteps(body.Hidden, clock.GetUtcNow());
                await db.SaveChangesAsync(ct);
                return Results.NoContent();
            }
            if (await db.CompanyOnboardings.SingleOrDefaultAsync(ct) is not { } row) return Results.NoContent();
            row.Hide(body.Hidden, clock.GetUtcNow());
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    /// <summary>204 cuando no hay nada que mostrar: ya se completó o la persona entró antes de que existiera la lista.</summary>
    private static async Task<IResult> Read(NexoDbContext db, ISystemDbContext system, ICurrentUser user, ITenantContext tenant, Evolution evolution, TimeProvider clock, CancellationToken ct)
    {
        if (!OnboardingEndpoints.IsOwner(user)) return await ReadMember(db, system, user, tenant, clock, ct);
        if (await db.CompanyOnboardings.SingleOrDefaultAsync(ct) is not { CompletedAt: null } row) return Results.NoContent();
        var now = clock.GetUtcNow();
        var company = await db.Companies.AsNoTracking().SingleAsync(c => c.Id == tenant.CompanyId, ct);
        if (row.WhatsAppConnectedAt is null && await Nexo.Api.Identity.AlertPreferenceEndpoints.ConnectedAsync(evolution, company.Id, ct)) row.ConnectWhatsApp(now);

        var members = await db.Memberships.CountAsync(m => m.Status == MembershipStatus.Active, ct);
        var invited = await db.Invitations.CountAsync(i => i.Status == InvitationStatus.Pending && i.ExpiresAt > now, ct);
        var free = company.EffectiveUserLimit() is { } limit ? Math.Max(0, limit - members - invited) : (int?)null;
        var service = company.UsesModule(Module.Service);
        var whatsApp = company.Plan?.Includes(PlanModule.WhatsApp) ?? true;
        var started = service ? await db.ServiceOrders.AnyAsync(ct) : await db.Sales.AnyAsync(ct);
        Step[] steps =
        [
            new("account", "Activar tu cuenta", "Tu acceso ya funciona", true, 0, "", ""),
            new("company", "Datos de la empresa y logo", "Salen en tus recibos", row.CompanyReviewedAt is not null, 2, "Completar", "/bienvenida/empresa"),
            new("team", "Invita a tu equipo", "Técnicos, cajeros y vendedores" + (free is null ? "" : free == 1 ? " · 1 cupo libre" : $" · {free} cupos libres"),
                members + invited > 1, 2, "Invitar", "/app/equipo/invitaciones"),
            new("documents", "Revisa tus documentos", "Tamaño A4, A5 o ticket, numeración y textos del recibo", row.DocumentsReviewedAt is not null, 3, "Revisar", "/app/configuracion/documentos"),
            new("whatsapp", "Conecta WhatsApp", "Avisa a tus clientes cuando su equipo esté listo", row.WhatsAppConnectedAt is not null, 4, "Conectar", "/app/configuracion/mensajes"),
            service ? new("order", "Registra tu primera orden", "Puedes crear el cliente en el mismo paso", started, 3, "Crear orden", "/app/servicio/recepcion")
                : new("order", "Registra tu primera venta", "Puedes crear el cliente en el mismo paso", started, 3, "Crear venta", "/app/ventas/nueva"),
        ];
        if (!whatsApp) steps = [.. steps.Where(s => s.Key != "whatsapp")];
        var completed = steps.All(s => s.Done);
        if (completed) row.Complete(now);
        if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync(ct);
        return completed ? Results.NoContent() : Results.Ok(new
        {
            companyName = company.Name, row.StartedAt, hidden = row.HiddenAt is not null, done = steps.Count(s => s.Done), total = steps.Length,
            minutes = steps.Where(s => !s.Done).Sum(s => s.Minutes), steps,
        });
    }

    private static Task<CompanyMembership?> MemberAsync(NexoDbContext db, ICurrentUser user, CancellationToken ct) =>
        db.Memberships.SingleOrDefaultAsync(m => m.UserId == user.UserId && m.FirstStepsAt != null && m.FirstStepsDoneAt == null, ct);

    private static async Task<IResult> ReadMember(NexoDbContext db, ISystemDbContext system, ICurrentUser user, ITenantContext tenant, TimeProvider clock, CancellationToken ct)
    {
        if (user.IsSupportSession || user.UserId is not { } me || await MemberAsync(db, user, ct) is not { } member) return Results.NoContent();
        var company = await db.Companies.AsNoTracking().SingleAsync(c => c.Id == tenant.CompanyId, ct);
        List<Step> steps =
        [
            new("account", "Activar tu cuenta", "Tu acceso ya funciona", true, 0, "", ""),
            new("alerts", "Elige cómo te avisamos", "En el celular, por correo o solo en Nexo", await Nexo.Api.Identity.AlertPreferenceEndpoints.Find(system, me, ct) is not null, 1,
                "Elegir", "/app/perfil/notificaciones"),
        ];
        bool Can(Module module) => company.UsesModule(module) && user.HasPermission(module, PermissionAction.Create);
        var service = Can(Module.Service);
        switch (member.Role)
        {
            case CompanyRole.Technician when service:
                steps.Add(new("order", "Atiende tu primera orden", "Recibe un equipo o anota un avance en una orden", await db.ServiceOrders.AnyAsync(o =>
                    o.ReceivedByUserId == me || o.StatusChanges.Any(s => s.ByUserId == me) || o.Notes.Any(n => n.ByUserId == me), ct), 3, "Ver órdenes", "/app/servicio/ordenes"));
                break;
            case CompanyRole.Inventory when Can(Module.Inventory):
                steps.Add(new("stock", "Registra tu primer movimiento", "Una entrada, una salida o un traslado de repuestos",
                    await db.StockMovements.AnyAsync(m => m.ByUserId == me, ct), 3, "Ir a inventario", "/app/inventario/repuestos"));
                break;
            case CompanyRole.FieldStaff when Can(Module.Visits):
                steps.Add(new("visit", "Atiende tu primera visita", "Marca tu llegada y anota lo que hiciste",
                    await db.Set<Nexo.Domain.Visits.VisitEvent>().AnyAsync(h => h.UserId == me, ct), 3, "Ver mis visitas", "/app/visitas"));
                break;
            case CompanyRole.CompanyAdmin or CompanyRole.GeneralManager or CompanyRole.Supervisor when service:
                steps.Add(new("order", "Registra tu primera orden", "Puedes crear el cliente en el mismo paso",
                    await db.ServiceOrders.AnyAsync(o => o.ReceivedByUserId == me, ct), 3, "Crear orden", "/app/servicio/recepcion"));
                break;
            case CompanyRole.Sales or CompanyRole.CompanyAdmin or CompanyRole.GeneralManager or CompanyRole.Supervisor when Can(Module.Sales):
                steps.Add(new("sale", "Registra tu primera venta", "Puedes crear el cliente en el mismo paso",
                    await db.Sales.AnyAsync(s => s.SoldByUserId == me, ct), 3, "Crear venta", "/app/ventas/nueva"));
                break;
        }
        if (steps.All(s => s.Done))
        {
            member.CompleteFirstSteps(clock.GetUtcNow());
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }
        return Results.Ok(new
        {
            companyName = company.Name, StartedAt = member.FirstStepsAt, hidden = member.FirstStepsHiddenAt is not null, done = steps.Count(s => s.Done), total = steps.Count,
            minutes = steps.Where(s => !s.Done).Sum(s => s.Minutes), steps,
        });
    }
}
