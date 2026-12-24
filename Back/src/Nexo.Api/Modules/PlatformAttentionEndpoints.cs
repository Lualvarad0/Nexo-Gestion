using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Application.Emails;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Domain.Support;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Api.Modules;

internal sealed record PlatformAttentionItem(string Type, string Title, string Detail, string Severity, string Action,
    Guid? TargetId = null, int Count = 1);

internal static class PlatformAttentionEndpoints
{
    public static void MapPlatformAttention(this RouteGroupBuilder platform) =>
        platform.MapGet("/attention", async (ISystemDbContext db, ITemplateMailer mailer, TimeProvider clock, CancellationToken ct) => Results.Ok(await ReadAsync(db, mailer, clock, ct)));

    public static async Task<IReadOnlyList<PlatformAttentionItem>> ReadAsync(ISystemDbContext db, ITemplateMailer mailer, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var cutoff = now.AddHours(-24);
        var testIds = await db.Companies.Where(company => company.IsTest).Select(company => company.Id).ToListAsync(ct);
        var items = new List<PlatformAttentionItem>();

        var unanswered = await (from ticket in db.Tickets.AsNoTracking()
                                join company in db.Companies.AsNoTracking() on ticket.CompanyId equals company.Id
                                where !company.IsTest && ticket.UltimoUsuarioEn <= cutoff &&
                                      (ticket.UltimoSoporteEn == null || ticket.UltimoSoporteEn < ticket.UltimoUsuarioEn) &&
                                      ticket.Estado != EstadoTicket.Cerrado && ticket.Estado != EstadoTicket.Resuelto
                                orderby ticket.Prioridad descending, ticket.UltimoUsuarioEn
                                select new { ticket.Id, ticket.Numero, ticket.Asunto, Company = company.Name, ticket.UltimoUsuarioEn })
            .Take(20).ToListAsync(ct);
        items.AddRange(unanswered.Select(ticket => new PlatformAttentionItem("support", $"{Ticket.Formatear(ticket.Numero)} · {ticket.Asunto}",
            $"{ticket.Company} · sin respuesta hace {Math.Max(1, (int)(now - ticket.UltimoUsuarioEn).TotalHours)} h", "high", "Responder", ticket.Id)));

        var expired = await (from invitation in db.Invitations.AsNoTracking()
                             join company in db.Companies.AsNoTracking() on invitation.CompanyId equals company.Id
                             where !company.IsTest && invitation.Kind == InvitationKind.Owner &&
                                   company.Status != CompanyStatus.Archived &&
                                   (invitation.Status == InvitationStatus.Expired || invitation.Status == InvitationStatus.Pending && invitation.ExpiresAt <= now)
                             select new { invitation.CompanyId, Company = company.Name, Owner = invitation.FullName, invitation.Email })
            .ToListAsync(ct);
        // «Al vencer, avisarme a mí» en la plantilla de la invitación.
        if (expired.Count > 0 && (await mailer.CurrentAsync(EmailTemplates.Invitation, ct)).NotifyExpiry)
        {
            var names = string.Join(", ", expired.Select(invitation => $"{invitation.Company} ({invitation.Owner})").Distinct().Take(12));
            items.Add(new("invitations", expired.Count == 1 ? "1 invitación de propietario vencida" : $"{expired.Count} invitaciones de propietario vencidas", names,
                "medium", expired.Count == 1 ? "Reenviar" : $"Reenviar las {expired.Count}", Count: expired.Count));
        }

        // Quien pidió un enlace nuevo sigue aquí hasta que se le reenvíe la invitación (o 7 días si ya tenía cuenta).
        var recently = now.AddDays(-7);
        var requests = await (from invitation in db.Invitations.AsNoTracking()
                              join company in db.Companies.AsNoTracking() on invitation.CompanyId equals company.Id
                              where !company.IsTest && invitation.LinkRequestedAt != null &&
                                    (invitation.Status != InvitationStatus.Accepted || invitation.LinkRequestedAt > recently) &&
                                    !db.Invitations.Any(other => other.CompanyId == invitation.CompanyId && other.Email == invitation.Email &&
                                                                 other.SentAt > invitation.LinkRequestedAt)
                              orderby invitation.LinkRequestedAt descending
                              select new { invitation.CompanyId, Company = company.Name, invitation.FullName, invitation.Email, invitation.LinkRequestedAt })
            .Take(20).ToListAsync(ct);
        items.AddRange(requests.Select(request => new PlatformAttentionItem("activation-link", $"{request.FullName} pide un enlace de activación",
            $"{request.Company} · {request.Email} · {request.LinkRequestedAt!.Value.ToOffset(TimeSpan.FromHours(-5)):dd/MM HH:mm}", "medium", "Ver empresa", request.CompanyId)));

        var companies = await db.Companies.AsNoTracking().Where(company => !company.IsTest).ToListAsync(ct);
        var companyIds = companies.Select(company => company.Id).ToList();
        var activeMembers = await db.Memberships.AsNoTracking().Where(member => companyIds.Contains(member.CompanyId) && member.Status == MembershipStatus.Active)
            .GroupBy(member => member.CompanyId).Select(group => new { CompanyId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.CompanyId, group => group.Count, ct);
        var currentInvitations = await db.Invitations.AsNoTracking().Where(invitation => companyIds.Contains(invitation.CompanyId) &&
            invitation.Status == InvitationStatus.Pending && invitation.ExpiresAt > now)
            .GroupBy(invitation => invitation.CompanyId).Select(group => new { CompanyId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.CompanyId, group => group.Count, ct);
        var settings = await db.PlatformSettings.AsNoTracking().SingleAsync(ct);
        var today = DateRules.Today(clock);
        foreach (var company in companies.Where(company => company.Status == CompanyStatus.Active))
        {
            if (Ending(company, today) is { } ending) items.Add(ending);
            if (company.EffectiveUserLimit() is not ({ } limit and > 0)) continue;
            var used = activeMembers.GetValueOrDefault(company.Id) + currentInvitations.GetValueOrDefault(company.Id);
            var state = PlanLimits.State(company, used, settings, now);
            if (state == LimitState.Grace)
                items.Add(new("capacity", $"{company.Name} pasó su límite", $"{used} de {limit} usuarios · en gracia" +
                    (PlanLimits.GraceEnds(company, settings) is { } ends ? $" hasta el {PlanLabels.Date(DateOnly.FromDateTime(ends.ToOffset(TimeSpan.FromHours(-5)).DateTime))}" : ""),
                    "medium", "Ver plan", company.Id));
            else if (state == LimitState.GraceEnded)
                items.Add(new("capacity", $"{company.Name} ya no puede invitar", $"{used} de {limit} usuarios · la gracia terminó", "high", "Ver plan", company.Id));
            else if ((decimal)used / limit >= .85m)
                items.Add(new("capacity", company.Name, $"{used} de {limit} espacios ocupados ({Math.Min(100, used * 100 / limit)} %)",
                    "medium", "Ver plan", company.Id));
        }

        items.AddRange(companies.Where(company => company.Status == CompanyStatus.Suspended)
            .Select(company => new PlatformAttentionItem("suspended", company.Name, company.StatusReason ?? "Empresa suspendida",
                "high", "Ver empresa", company.Id)));

        var errors = await db.ServerErrors.AsNoTracking().Where(error => error.OccurredAt >= cutoff &&
                (error.CompanyId == null || !testIds.Contains(error.CompanyId.Value)))
            .GroupBy(error => error.Endpoint).Select(group => new { Endpoint = group.Key, Count = group.Count(), Last = group.Max(error => error.OccurredAt) })
            .OrderByDescending(group => group.Count).Take(10).ToListAsync(ct);
        items.AddRange(errors.Select(error => new PlatformAttentionItem("server-error", $"{error.Count} {(error.Count == 1 ? "error" : "errores")} 500 · {error.Endpoint}",
            $"Último: {error.Last:dd/MM HH:mm}", "high", "Ver errores", Count: error.Count)));

        return items;
    }

    /// <summary>Cortesías y pruebas por terminar, con lo que pasará. Si se eligió «Avisarme», sigue aquí hasta que se decida.</summary>
    private static PlatformAttentionItem? Ending(Company company, DateOnly today)
    {
        if (company.Subscription is not { Until: { } until } terms || !terms.EndsSoon(today)) return null;
        var days = terms.DaysLeft(today)!.Value;
        var decide = terms.AtEnd == PlanEnd.NotifyMe;
        if (days < 0 && !decide) return null; // La regla ya se cumplió o espera a que se activen los cobros.
        var what = terms.Payment == PlanPayment.Trial ? "prueba" : "cortesía";
        var when = days < 0 ? $"terminó el {PlanLabels.Date(until)}" : days == 0 ? "termina hoy" : days == 1 ? "termina mañana" : $"termina en {days} días";
        var then = decide ? days < 0 ? "sigue con todo su plan hasta que decidas" : "decide qué sigue"
            : terms.AtEnd == PlanEnd.MoveToBasic ? "pasará a Básico" : "pasará a pagado cuando haya cobros";
        return new("plan-ending", $"La {what} de {company.Name} {when}", $"Plan {company.Plan?.Name} · {then}", days < 0 ? "high" : "medium", "Decidir", company.Id);
    }
}
