using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Api.Modules;

/// <summary>Tarjeta «Primeros pasos» del propietario. Cada tarea se da por hecha al cumplirse, sin marcarla a mano.</summary>
internal static class FirstSteps
{
    internal sealed record Step(string Key, string Title, string Detail, bool Done, int Minutes, string Action, string Link);
    internal sealed record Visibility(bool Hidden);

    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/steps", Read);
        group.MapPut("/steps", async (Visibility body, NexoDbContext db, ICurrentUser user, TimeProvider clock, CancellationToken ct) =>
        {
            if (!OnboardingEndpoints.IsOwner(user)) return OnboardingEndpoints.OnlyOwner();
            if (await db.CompanyOnboardings.SingleOrDefaultAsync(ct) is not { } row) return Results.NoContent();
            row.Hide(body.Hidden, clock.GetUtcNow());
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    /// <summary>204 cuando no hay nada que mostrar: ya se completó, la empresa es anterior o quien pregunta no es el propietario.</summary>
    private static async Task<IResult> Read(NexoDbContext db, ICurrentUser user, ITenantContext tenant, Evolution evolution, TimeProvider clock, CancellationToken ct)
    {
        if (!OnboardingEndpoints.IsOwner(user)) return Results.NoContent();
        if (await db.CompanyOnboardings.SingleOrDefaultAsync(ct) is not { CompletedAt: null } row) return Results.NoContent();
        var now = clock.GetUtcNow();
        var company = await db.Companies.AsNoTracking().SingleAsync(c => c.Id == tenant.CompanyId, ct);
        if (row.WhatsAppConnectedAt is null && await ConnectedAsync(evolution, company.Id, ct)) row.ConnectWhatsApp(now);

        var members = await db.Memberships.CountAsync(m => m.Status == MembershipStatus.Active, ct);
        var invited = await db.Invitations.CountAsync(i => i.Status == InvitationStatus.Pending && i.ExpiresAt > now, ct);
        var free = company.EffectiveUserLimit() is { } limit ? Math.Max(0, limit - members - invited) : (int?)null;
        var service = !company.DisabledModules.Contains(nameof(Module.Service));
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
        var completed = steps.All(s => s.Done);
        if (completed) row.Complete(now);
        if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync(ct);
        return completed ? Results.NoContent() : Results.Ok(new
        {
            companyName = company.Name, row.StartedAt, hidden = row.HiddenAt is not null, done = steps.Count(s => s.Done), total = steps.Length,
            minutes = steps.Where(s => !s.Done).Sum(s => s.Minutes), steps,
        });
    }

    /// <summary>El inicio no espera a WhatsApp más de dos segundos.</summary>
    private static async Task<bool> ConnectedAsync(Evolution evolution, Guid company, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try { return (await evolution.State(company, "state", timeout.Token)).Connected; }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException) { return false; }
    }
}
