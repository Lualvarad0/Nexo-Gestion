using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexo.Application.Common;
using Nexo.Application.Emails;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Infrastructure.Services;

/// <summary>Usa su propio contexto de datos para no guardar cambios a medias de quien pide el envío.</summary>
internal sealed partial class TemplateMailer(IServiceScopeFactory scopes, IOptions<EmailOptions> options, TimeProvider clock, ILogger<TemplateMailer> logger)
    : ITemplateMailer
{
    public async Task<EmailTemplateVersion> CurrentAsync(string key, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await Current(Db(scope), key).FirstAsync(cancellationToken);
    }

    public async Task SendAsync(TemplateMail mail, CancellationToken cancellationToken)
    {
        // El correo sale después de guardar la operación: si falla, se registra y no la deshace.
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = Db(scope);
            var template = await Current(db, mail.Key).FirstAsync(cancellationToken);
            var delivery = EmailDelivery.Start(template, mail.InvitationId, clock.GetUtcNow());
            db.EmailDeliveries.Add(delivery);
            await db.SaveChangesAsync(cancellationToken);

            var definition = EmailTemplates.Find(mail.Key)!;
            var links = scope.ServiceProvider.GetRequiredService<IAppLinks>();
            var message = EmailTemplateEngine.Compose(definition, template.Content(), mail) with
            {
                Tracking = new(links.Page($"/api/v1/correos/{delivery.Id}/abierto.gif"),
                    definition.Clicks ? $"{mail.ActionUrl}{(mail.ActionUrl.Contains('?', StringComparison.Ordinal) ? '&' : '?')}correo={delivery.Id}" : null),
                PropagateFailure = true,
            };
            await scope.ServiceProvider.GetRequiredService<IEmailSender>().SendAsync(message, cancellationToken);
            if (options.Value.Mode == EmailMode.Log) return;
            delivery.Deliver(clock.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !mail.PropagateFailure)
        {
            LogFailed(ex, mail.Key);
        }
    }

    private static NexoDbContext Db(AsyncServiceScope scope) => (NexoDbContext)scope.ServiceProvider.GetRequiredService<ISystemDbContext>();

    private static IQueryable<EmailTemplateVersion> Current(NexoDbContext db, string key) =>
        db.EmailTemplates.AsNoTracking().Where(t => t.Key == key).OrderByDescending(t => t.Version);

    [LoggerMessage(Level = LogLevel.Error, Message = "No se pudo enviar el correo de la plantilla {Template}")]
    private partial void LogFailed(Exception ex, string template);
}
