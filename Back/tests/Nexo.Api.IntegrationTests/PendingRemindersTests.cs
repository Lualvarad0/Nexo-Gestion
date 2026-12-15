using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Api.Modules;
using Nexo.Application.Common;
using Nexo.Application.Visits;

namespace Nexo.Api.IntegrationTests;

public sealed class PendingRemindersTests(NexoApiFactory factory)
{
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2030, 1, 15, 14, 0, 0, TimeSpan.Zero);
    }

    private sealed class Inbox : IEmailSender
    {
        public bool Fail { get; set; }
        public readonly List<EmailMessage> Messages = [];
        public Task SendAsync(EmailMessage message, CancellationToken ct)
        {
            if (Fail) throw new IOException("SMTP de prueba desconectado");
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void Push_is_signed_for_the_provider_and_contains_no_customer_data()
    {
        Assert.False(PendingPush.Allowed(new Uri("https://localhost/")));
        Assert.False(PendingPush.Allowed(new Uri("https://fcm.googleapis.com.example.org/send")));
        var endpoint = new Uri("https://fcm.googleapis.com/send/example");
        Assert.True(PendingPush.Allowed(endpoint));
        using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        using var request = PendingPush.CreateRequest(key, endpoint, DateTimeOffset.UtcNow);
        var jwt = request.Headers.GetValues("Authorization").Single().Split(',')[0]["vapid t=".Length..].Split('.');
        Assert.True(key.VerifyData(System.Text.Encoding.ASCII.GetBytes(jwt[0] + "." + jwt[1]),
            Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlDecode(jwt[2]), System.Security.Cryptography.HashAlgorithmName.SHA256));
        Assert.Null(request.Content);
    }

    [Fact]
    public async Task Bell_respects_assignment_and_company()
    {
        var ct = TestContext.Current.CancellationToken;
        var (tech, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        const string path = "/api/v1/profile/pendientes";
        var mine = (await tech.GetFromJsonAsync<PendingList>(path, ct))!;
        var team = (await owner.GetFromJsonAsync<PendingList>(path, ct))!;
        Assert.False(mine.Team);
        Assert.All(mine.Items, item => Assert.Null(item.Decision));
        Assert.True(team.Team);
        Assert.NotEmpty(mine.Items);
        var first = mine.Items[0];
        var response = await tech.PostAsync($"{path}/{first.Key}/posponer", null, ct);
        response.EnsureSuccessStatusCode();
        Assert.DoesNotContain((await tech.GetFromJsonAsync<PendingList>(path, ct))!.Items, i => i.Key == first.Key);
        Assert.Contains((await owner.GetFromJsonAsync<PendingList>(path, ct))!.Items, i => i.Key == first.Key);
        Assert.All(mine.Items, item => Assert.Contains(team.Items, other => other with { Decision = null } == item));
        Assert.Equal(team.Items.Count(x => x.Overdue), team.Late);
        Assert.Equal(team.Total, team.Items.Select(x => (x.Kind, x.Code)).Distinct().Count());
        Assert.Equal(team.Items.OrderByDescending(x => x.Overdue).ThenBy(x => x.Date), team.Items);
    }

    [Fact]
    public async Task Summary_is_once_per_user_company_day_and_rejects_unknown_company()
    {
        var ct = TestContext.Current.CancellationToken;
        var (_, auth) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var inbox = new Inbox();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IEmailSender>(inbox);
            services.AddSingleton<TimeProvider>(new Clock());
        }));
        using var scope = host.Services.CreateScope();
        var job = scope.ServiceProvider.GetRequiredService<PendingDigestRecipient>();
        var company = auth.Session.Workspace!.Id;
        var id = auth.Session.User.Id;
        Assert.False(await job.SendAsync(Guid.NewGuid(), id, ct));
        inbox.Fail = true;
        await Assert.ThrowsAsync<IOException>(() => job.SendAsync(company, id, ct));
        inbox.Fail = false;
        Assert.True(await job.SendAsync(company, id, ct));
        Assert.False(await job.SendAsync(company, id, ct));
        var message = Assert.Single(inbox.Messages, message => message.Subject.StartsWith("Resumen diario"));
        Assert.Equal(auth.Session.User.Email, message.To);
        Assert.True(message.PropagateFailure);
        Assert.NotEmpty(message.Details);
    }
}
