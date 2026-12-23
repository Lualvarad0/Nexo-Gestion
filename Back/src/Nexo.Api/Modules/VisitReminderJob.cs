using Hangfire;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Platform;
using Nexo.Domain.Visits;

namespace Nexo.Api.Modules;

public sealed class VisitReminderJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<VisitReminderJob> logger)
{
    [DisableConcurrentExecution(60)]
    public async Task RunAsync(CancellationToken ct)
    {
        var tomorrow = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(-5)).DateTime).AddDays(1);
        var marker = $"Recordatorio automático · {tomorrow:yyyy-MM-dd}";
        await using var readScope = scopes.CreateAsyncScope();
        var db = readScope.ServiceProvider.GetRequiredService<ISystemDbContext>();
        var candidates = await db.Visits.AsNoTracking()
            .Where(v => v.Date == tomorrow && (v.Status == VisitStatus.Pending || v.Status == VisitStatus.Rescheduled)
                && !v.Events.Any(e => e.Comment == marker) && db.Companies.Any(c => c.Id == v.CompanyId && c.Status == CompanyStatus.Active))
            .OrderBy(v => v.CompanyId).ThenBy(v => v.Time)
            .Select(v => new { v.Id, v.CompanyId }).ToListAsync(ct);
        Guid? previous = null;
        foreach (var item in candidates)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var services = scope.ServiceProvider;
                var context = services.GetRequiredService<ISystemDbContext>();
                var visit = await context.Visits.SingleOrDefaultAsync(v => v.Id == item.Id && v.Date == tomorrow &&
                    !v.Events.Any(e => e.Comment == marker), ct);
                if (visit == null) continue;
                if (previous == item.CompanyId) await Task.Delay(TimeSpan.FromSeconds(Random.Shared.Next(5,16)), clock, ct);
                var sent = await services.GetRequiredService<VisitMessenger>().Send(item.Id, "RecordatorioVisita", ct, tomorrow);
                if (sent == (null, null)) continue;
                previous = item.CompanyId;
                if (sent.Manual != null || sent.Status == "Sin teléfono ni correo de contacto.")
                {
                    await services.GetRequiredService<MessagingAlert>().Notify(item.CompanyId,
                        $"No se pudo enviar el recordatorio de {visit.Code}. Contacta al cliente desde Visitas en sitio.", ct);
                }
                // El evento identifica esta cita. Una reprogramación a otro día habilita otro recordatorio.
                visit.RecordFieldEvent(visit.Status, clock.GetUtcNow(), Guid.Empty, marker);
                await context.SaveChangesAsync(ct);
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Recordatorio de visita {Id} pendiente: {Reason}", item.Id, error.GetType().Name);
            }
        }
    }
}
