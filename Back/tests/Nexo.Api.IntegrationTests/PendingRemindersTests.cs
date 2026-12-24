using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Api.Modules;
using Nexo.Application.Common;
using Nexo.Application.Visits;

namespace Nexo.Api.IntegrationTests;

public sealed class PendingRemindersTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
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
        Assert.All(team.Items.Where(i => i.Kind == "visit"), i => Assert.Matches("Visita · (vence|venció) ", i.Reason));
        Assert.NotEmpty(mine.Items);
        var first = mine.Items[0];
        var response = await tech.PostAsync($"{path}/{first.Key}/posponer", null, ct);
        response.EnsureSuccessStatusCode();
        Assert.DoesNotContain((await tech.GetFromJsonAsync<PendingList>(path, ct))!.Items, i => i.Key == first.Key);
        var after = (await owner.GetFromJsonAsync<PendingList>(path, ct))!;
        Assert.Equal(team.Total, after.Total);
        Assert.All(mine.Items.Where(i => i.Kind != "order"), item => Assert.Contains(item, team.Items));
        Assert.Contains(team.Items, item => item.Decision == "stock" && item.Filter == "Low");
        Assert.Contains(team.Items, item => item.Decision == "plan");
        Assert.Equal(team.Items.Count(x => x.Overdue), team.Late);
        Assert.Equal(team.Total, team.Items.Select(x => (x.Kind, x.Code)).Distinct().Count());
        Assert.Equal(team.Items.OrderBy(x => x.Decision != null ? 0 : x.Overdue ? 1 : 2).ThenBy(x => x.Decision == null ? x.Date : default), team.Items);
    }

    [Fact]
    public void Relative_dates_use_local_calendar_days()
    {
        var today = new DateOnly(2026, 12, 15);
        Assert.Equal("vence hoy 14:00", PendingReminders.Relative(today, today, new TimeOnly(14, 0)));
        Assert.Equal("venció ayer", PendingReminders.Relative(today.AddDays(-1), today));
        Assert.Equal("venció hace 21 días", PendingReminders.Relative(today.AddDays(-21), today));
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
        var message = Assert.Single(inbox.Messages, message => message.Subject == "Así le fue hoy a TecnoSur");
        Assert.Equal(auth.Session.User.Email, message.To);
        Assert.True(message.PropagateFailure);
        Assert.NotEmpty(message.Details);
    }
}
