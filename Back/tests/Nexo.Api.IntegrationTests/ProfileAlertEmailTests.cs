using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Api.Identity;
using Nexo.Application.Common;

namespace Nexo.Api.IntegrationTests;

public sealed class ProfileAlertEmailTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    [Fact]
    public async Task Support_mail_is_routed_for_the_user_but_an_opted_out_event_is_skipped()
    {
        var (_, login) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var fake = new CapturedEmail();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddSingleton<IEmailSender>(fake)));
        using var scope = host.Services.CreateScope();
        var alerts = scope.ServiceProvider.GetRequiredService<ProfileAlertEmail>();
        var company = login.Session.Workspace!.Id;
        var user = login.Session.User.Id;

        await alerts.Send(company, user, "support", "Soporte respondió tu ticket", "Abre Nexo.", "/app/soporte");
        await alerts.Send(company, user, "kit", "Reposición", "Abre Nexo.", "/app/inventario");
        await alerts.Send(Guid.Empty, user, "support", "Soporte", "No corresponde a esta empresa.", "/app/soporte");

        var sent = Assert.Single(fake.Messages);
        Assert.Equal("mvelez@tecnosur.ec", sent.To);
        Assert.Equal("Soporte respondió tu ticket", sent.Subject);
    }

    private sealed class CapturedEmail : IEmailSender
    {
        public List<EmailMessage> Messages { get; } = [];
        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }
}
