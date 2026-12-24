using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Support;

namespace Nexo.Api.Modules;

internal static class SupportBoard
{
    public static async Task<IResult> Read(ISystemDbContext db, TimeProvider clock, IConfiguration settings, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var since = now.AddDays(-31);
        var rows = await db.Tickets.AsNoTracking().OrderByDescending(t=>t.ActualizadoEn)
            .Select(t=>new { t.Id,t.CompanyId,code=Ticket.Formatear(t.Numero),t.Asunto,t.Tipo,t.Modulo,t.Estado,t.Prioridad,t.AsignadoAId,
                t.CreadoEn,t.ResueltoEn,t.PrimeraRespuestaEn,t.Calificacion,t.UltimoUsuarioEn,
                ultimoSoporteEn=db.TicketMensajes.Where(m=>m.TicketId==t.Id && m.EsSoporte && !m.EsNotaInterna && m.AutorId!=null)
                    .Max(m=>(DateTimeOffset?)m.CreadoEn),
                unread=t.SoporteLeidoEn==null || t.SoporteLeidoEn<t.UltimoUsuarioEn }).ToListAsync(ct);
        var accesses = await db.SupportGrants.AsNoTracking().Where(g=>g.StartedAt>=since || g.ExpiresAt>now)
            .OrderByDescending(g=>g.StartedAt).Select(g=>new {g.CompanyId,g.StartedAt,g.EndedAt,g.ExpiresAt,g.Ticket}).ToListAsync(ct);
        var members = await db.Memberships.Where(m=>m.Status==MembershipStatus.Active).GroupBy(m=>m.CompanyId)
            .Select(g=>new {id=g.Key,users=g.Count(),last=g.Max(m=>m.LastAccessAt)}).ToDictionaryAsync(m=>m.id,ct);
        var errors = await db.ServerErrors.Where(e=>e.CompanyId!=null && e.Code==500 && e.OccurredAt>=now.AddHours(-24))
            .GroupBy(e=>e.CompanyId!.Value).Select(g=>new {id=g.Key,n=g.Count()}).ToDictionaryAsync(e=>e.id,e=>e.n,ct);
        var companies = await db.Companies.AsNoTracking().ToListAsync(ct);
        return Results.Ok(new {now,goal=Math.Clamp(settings.GetValue("Support:FirstResponseHours",8),1,720),accesses,tickets=rows,
            companies=companies.Select(c=>new {c.Id,c.Name,c.LogoInitials,c.LogoBackground,c.Plan,
                limit=c.EffectiveUserLimit(),users=members.GetValueOrDefault(c.Id)?.users??0,
                last=members.GetValueOrDefault(c.Id)?.last,errors=errors.GetValueOrDefault(c.Id)})});
    }
}
