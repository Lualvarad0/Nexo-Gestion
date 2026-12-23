using Hangfire;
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

internal sealed class HealthHistory(NexoDbContext db,HealthMonitor monitor,TimeProvider clock)
{
    private DbSet<SystemHealthSnapshot> Rows => db.Set<SystemHealthSnapshot>();
    internal static string Build => typeof(HealthHistory).Assembly.GetName().Version+"@"+(Environment.GetEnvironmentVariable("NEXO_COMMIT")??"sin identificar");

    [DisableConcurrentExecution(60)]
    public async Task Sample(CancellationToken ct)
    {
        var probes=await monitor.Read(ct);
        var now=clock.GetUtcNow();
        Rows.AddRange(probes.Select(p=>new SystemHealthSnapshot(p.Id,p.State,p.Ms,now,Build)));
        await db.SaveChangesAsync(ct);
        await Rows.Where(s=>s.At<now.AddDays(-90)).ExecuteDeleteAsync(ct);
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
        return new {now,services};
    }
}
