using Hangfire;
using Hangfire.Storage;
using Nexo.Domain.Common;
using Nexo.Application.Common;
using Microsoft.EntityFrameworkCore;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Api.Modules;

public static class Availability
{
    public static double? Percent(IEnumerable<string> values)
    {
        var samples=values.ToArray();
        return samples.Length==0?null:Math.Round(100d*samples.Count(s=>s!="Caído")/samples.Length,2);
    }
    public static string Worst(IEnumerable<string> states) => states.Contains("Caído")?"Caído":states.Contains("Aviso")?"Aviso":"Operativo";
}

public record HealthEvent(DateTimeOffset At,string Title,string Status, DateTimeOffset? Closed=null);

internal sealed class HealthHistory(NexoDbContext db,HealthMonitor monitor,TimeProvider clock,IServiceProvider provider)
{
    private DbSet<SystemHealthSnapshot> Rows => db.Set<SystemHealthSnapshot>();
    internal static string Build => typeof(HealthHistory).Assembly.GetName().Version+"@"+(Environment.GetEnvironmentVariable("NEXO_COMMIT")??"sin identificar");

    public async Task Deployment(CancellationToken ct)
    {
        var previous=await Rows.Where(x=>x.Service=="release").OrderByDescending(x=>x.At).FirstOrDefaultAsync(ct);
        if(previous?.Build==Build)return;
        Rows.Add(new("release","Operativo",0,clock.GetUtcNow(),Build));
        await db.SaveChangesAsync(ct);
        var platform=provider.GetRequiredService<ISystemDbContext>();
        platform.AuditLogs.Add(AuditLog.Create(AuditScope.Platform,AuditCategory.System,null,clock.GetUtcNow(),null,"Script de despliegue",
            "system.deployed","Desplegó la versión "+Build,"Release",detail:new AuditDetail{Object="versión "+Build,Automatic=true,
                Changes=[new("Versión",previous?.Build,Build)]}));
        await platform.SaveChangesAsync(ct);
    }

    [DisableConcurrentExecution(60)]
    public async Task Sample(CancellationToken ct)
    {
        var probes=await monitor.Read(ct);
        var now=clock.GetUtcNow();
        foreach(var metric in await Metrics(now,ct))
            Rows.Add(new(metric.Key,"Operativo",metric.Value,now,Build));
        Rows.AddRange(probes.Select(p=>new SystemHealthSnapshot(p.Id,p.State,p.Ms,now,Build)));
        await db.SaveChangesAsync(ct);
        // Los despliegues se conservan: de ahí salen la versión anterior y su fecha.
        var days=provider.GetRequiredService<Nexo.Application.Platform.IPlatformSettings>().Read<Nexo.Application.Platform.RetentionSettings>().HealthDays;
        await Rows.Where(s=>s.At<now.AddDays(-days) && s.Service!="release").ExecuteDeleteAsync(ct);
    }

    private async Task<Dictionary<string,long>> Metrics(DateTimeOffset now,CancellationToken ct)
    {
        var values=new Dictionary<string,long>{{"online",SupportHub.ActiveConnections}};
        try {
            values["errors"]=await db.ServerErrors.CountAsync(e=>e.OccurredAt>=now.AddDays(-1),ct);
            if(provider.GetService<JobStorage>() is {} storage)
                values["completed"]=storage.GetMonitoringApi().GetStatistics().Succeeded;
        } catch(Exception) when(!ct.IsCancellationRequested) { /* Omit unavailable counters. */ }
        return values;
    }

    private static readonly Dictionary<string,string> Titles=new(){
        ["platform.health"]="Salud del sistema",["company.pending-push"]="Avisos a dispositivos",
        ["company.pending-digest"]="Resumen diario",["company.alerts"]="Avisos por correo",["invitation-reminders"]="Recordatorios de activación",["visits.reminders"]="Recordatorios de visitas",
        ["expire-invitations"]="Vencimiento de invitaciones",["close-resolved-tickets"]="Cierre de tickets",
        ["platform-purge-expired-test-companies"]="Limpieza de empresas de prueba",
        ["platform-audit-integrity"]="Verificación de la auditoría",["platform.alerts"]="Avisos a superadministradores",
        [Nexo.Infrastructure.Services.MoveFilesJob.Id]="Traslado de fotos a S3",
        [Nexo.Infrastructure.Identity.SupportSessions.Id]="Vencimiento de accesos de soporte"
    };
    private object? Jobs()
    {
        try {
            if(provider.GetService<JobStorage>() is not {} storage)return null;
            using var connection=storage.GetConnection();
            var stats=storage.GetMonitoringApi().GetStatistics();
            var tasks=connection.GetRecurringJobs().Where(x=>Titles.ContainsKey(x.Id)).Select(x=>{
                var state=x.LastJobId==null?null:connection.GetStateData(x.LastJobId);
                long? ms=state!=null && state.Data.TryGetValue("PerformanceDuration",out var raw)
                    && long.TryParse(raw,out var value)?value:null;
                return new {x.Id,name=Titles[x.Id],x.LastExecution,x.NextExecution,x.Cron,ms,x.LastJobState};
            }).ToArray();
            return new {tasks,stats.Servers,stats.Enqueued,stats.Processing,stats.Failed,stats.Succeeded};
        } catch {return null;}
    }

    public async Task<IResult> Trigger(string id,ICurrentUser actor,CancellationToken ct)
    {
        if(!Titles.TryGetValue(id,out var title))return Results.NotFound();
        if(provider.GetService<IRecurringJobManager>() is not {} manager)return Results.StatusCode(503);
        var platform=provider.GetRequiredService<ISystemDbContext>();
        platform.AuditLogs.Add(AuditLog.Create(AuditScope.Platform,AuditCategory.System,null,clock.GetUtcNow(),
            actor.UserId,actor.Name,"health.trigger","Solicitó ejecutar "+title,"RecurringJob",id,detail:new AuditDetail{Object=title}));
        await platform.SaveChangesAsync(ct);
        manager.Trigger(id);
        return Results.Accepted();
    }

    public async Task<object> Report(CancellationToken ct)
    {
        var probes=await monitor.Read(ct);
        var now=clock.GetUtcNow();
        var rows=new List<SystemHealthSnapshot>();
        if(probes.Single(x=>x.Id=="db").State!="Caído")
            rows=await Rows.AsNoTracking().Where(s=>s.At>=now.AddDays(-90)).OrderBy(x=>x.At).ToListAsync(ct);
        var today=now.ToOffset(TimeSpan.FromHours(-5)).Date;
        var services=probes.Select(probe=>{
            var history=rows.Where(s=>s.Service==probe.Id).ToArray();
            var days=history.GroupBy(s=>s.At.ToOffset(TimeSpan.FromHours(-5)).Date)
                .ToDictionary(g=>g.Key,g=>Availability.Worst(g.Select(x=>x.State)));
            return new {probe.Id,probe.Name,probe.External,probe.State,probe.Ms,probe.Checks,
                days=Enumerable.Range(-29,30).Select(i=>days.GetValueOrDefault(today.AddDays(i))),
                availability=Availability.Percent(history.Where(x=>x.At>=now.AddDays(-30)).Select(x=>x.State)),
                latency=history.TakeLast(48).Select(x=>x.Ms)};
        });
        var events=rows.Where(x=>x.Service=="release").Select(x=>new HealthEvent(x.At,x.Build,"Despliegue")).ToList();
        foreach(var probe in probes)
        {
            HealthEvent? active=null;
            foreach(var sample in rows.Where(x=>x.Service==probe.Id))
            {
                if(sample.State=="Operativo"){
                    if(active!=null)events.Add(active with {Closed=sample.At});
                    active=null;
                }
                else if(active==null)active=new(sample.At,probe.Name,sample.State);
                else if(sample.State=="Caído")active=active with {Status="Caído"};
            }
            if(active!=null)events.Add(active);
        }
        var counters=await Metrics(now,ct);
        var samples=rows.Where(x=>probes.Any(p=>p.Id==x.Service)).ToArray();
        var periods=new[]{1,7,30,90}.Select(n=>{
            var window=samples.Where(x=>x.At>=now.AddDays(-n)).ToArray();
            var ms=window.Where(x=>x.Service=="api").Select(x=>x.Ms).Order().ToArray();
            return new {n,up=Availability.Percent(window.Select(x=>x.State)),
                p95=ms.Length==0?(long?)null:ms[(int)Math.Ceiling(ms.Length*.95)-1],
                trend=window.GroupBy(x=>x.At).TakeLast(32).Select(g=>Availability.Percent(g.Select(x=>x.State)))};
        }).ToArray();
        var series=counters.Keys.Append("api").ToDictionary(k=>k,k=>rows.Where(x=>x.Service==k).TakeLast(32).Select(x=>x.Ms));
        return new {now,deployed=rows.LastOrDefault(x=>x.Service=="release")?.At,jobs=Jobs(),periods,counters,series,services,events=events.OrderByDescending(e=>e.At).Take(50), build=Build};
    }
}
