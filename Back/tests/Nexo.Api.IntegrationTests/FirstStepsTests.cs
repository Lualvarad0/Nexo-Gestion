using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Application.Common;
using Nexo.Infrastructure.Persistence;
using Nexo.Infrastructure.Services;

namespace Nexo.Api.IntegrationTests;

public sealed class FirstStepsTests(ActivationHost host) : IClassFixture<ActivationHost>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<Dictionary<string, bool>> StepsAsync(HttpClient client)
    {
        var body = await client.GetFromJsonAsync<JsonElement>("/api/v1/onboarding/steps", Ct);
        return body.GetProperty("steps").EnumerateArray().ToDictionary(s => s.GetProperty("key").GetString()!, s => s.GetProperty("done").GetBoolean());
    }

    [Fact]
    public async Task Steps_are_ticked_by_themselves_and_the_list_goes_away_when_finished()
    {
        var (company, _, owner, _) = await host.ActivateOwnerAsync();
        using var session = owner;
        var steps = await StepsAsync(owner);
        Assert.Equal(["account", "company", "team", "documents", "whatsapp", "order"], steps.Keys);
        Assert.Equal(["account"], steps.Where(s => s.Value).Select(s => s.Key));

        (await owner.PutAsJsonAsync("/api/v1/onboarding/company", new
        {
            name = "Taller", legalName = "Taller S.A.", taxId = "", city = "", phone = "", address = "", activity = "TechnicalService", receiptFormat = "a5",
        }, Ct)).EnsureSuccessStatusCode();
        (await owner.PutAsJsonAsync("/api/v1/settings/documents", new { receiptFormat = "ticket80" }, Ct)).EnsureSuccessStatusCode();
        using var member = await host.ActivateMemberAsync(owner);
        steps = await StepsAsync(owner);
        Assert.Equal(["account", "company", "documents", "team"], steps.Where(s => s.Value).Select(s => s.Key).Order());

        // El colaborador ve una más corta, según su rol, y la oculta sin tocar la del propietario.
        Assert.Equal(["account", "alerts", "order"], (await StepsAsync(member)).Keys);
        (await member.PutAsJsonAsync("/api/v1/onboarding/steps", new { hidden = true }, Ct)).EnsureSuccessStatusCode();
        Assert.True((await member.GetFromJsonAsync<JsonElement>("/api/v1/onboarding/steps", Ct)).GetProperty("hidden").GetBoolean());
        Assert.False((await owner.GetFromJsonAsync<JsonElement>("/api/v1/onboarding/steps", Ct)).GetProperty("hidden").GetBoolean());
        await SqlAsync($"UPDATE company_memberships SET role = 'ReadOnly' WHERE company_id = {company} AND role = 'Technician'");
        Assert.Equal(["account", "alerts"], (await StepsAsync(member)).Keys);
        (await member.PutAsJsonAsync("/api/v1/profile/avisos", new { push = false, email = true, whatsApp = false, emailAddress = "", topics = new { } }, Ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NoContent, (await member.GetAsync("/api/v1/onboarding/steps", Ct)).StatusCode);

        (await owner.PutAsJsonAsync("/api/v1/onboarding/steps", new { hidden = true }, Ct)).EnsureSuccessStatusCode();
        Assert.True((await owner.GetFromJsonAsync<JsonElement>("/api/v1/onboarding/steps", Ct)).GetProperty("hidden").GetBoolean());

        // Sin servicio técnico, el último paso es la primera venta. WhatsApp y la venta se dan por hechos en la base.
        await SqlAsync($"UPDATE company_onboarding SET whats_app_connected_at = now() WHERE company_id = {company}");
        Assert.Equal(["order"], (await StepsAsync(owner)).Where(s => !s.Value).Select(s => s.Key));
        await SqlAsync($"UPDATE company_onboarding SET completed_at = now() WHERE company_id = {company}");
        Assert.Equal(HttpStatusCode.NoContent, (await owner.GetAsync("/api/v1/onboarding/steps", Ct)).StatusCode);
    }

    [Fact]
    public async Task Companies_from_before_do_not_get_the_list()
    {
        using var owner = await host.LoginAsync("hmendoza@tecnosur.ec");
        Assert.Equal(HttpStatusCode.NoContent, (await owner.GetAsync("/api/v1/onboarding/steps", Ct)).StatusCode);
    }

    [Fact]
    public async Task Reminders_go_out_on_day_three_and_one_day_before_and_their_links_work()
    {
        var (company, email, original) = await host.InviteOwnerAsync();
        var sentAt = Noon();
        await SqlAsync($"UPDATE invitations SET sent_at = {sentAt}, expires_at = {sentAt.AddDays(7)} WHERE company_id = {company}");
        int Mails() => host.Mail.To(email).Count;

        await RemindAsync(sentAt.AddDays(2));
        Assert.Equal(1, Mails());
        await RemindAsync(sentAt.AddDays(3).AddHours(10)); // de madrugada no se escribe a nadie
        Assert.Equal(1, Mails());
        await RemindAsync(sentAt.AddDays(3));
        await RemindAsync(sentAt.AddDays(4));
        Assert.Equal(2, Mails());
        Assert.StartsWith("Hernán, tu cuenta de ", host.Mail.To(email)[^1].Subject);
        var third = host.Mail.Token(email);
        await RemindAsync(sentAt.AddDays(6).AddHours(1));
        await RemindAsync(sentAt.AddDays(6).AddHours(2));
        Assert.Equal(3, Mails());
        Assert.StartsWith("El enlace vence el ", host.Mail.To(email)[^1].Preheader);

        // Los tres enlaces abren la misma invitación y al activarla dejan de servir juntos.
        var last = host.Mail.Token(email);
        foreach (var token in new[] { original, third, last }) Assert.Equal("Valid", await StateAsync(token));
        await host.AcceptAsync(third);
        foreach (var token in new[] { original, third, last }) Assert.Equal("Used", await StateAsync(token));

        await using var scope = host.Host.Services.CreateAsyncScope();
        var actions = await scope.ServiceProvider.GetRequiredService<ISystemDbContext>().AuditLogs.Where(a => a.CompanyId == company && a.Action.StartsWith("invitation."))
            .Select(a => a.Action).ToListAsync(Ct);
        Assert.Equal(2, actions.Count(a => a == "invitation.reminded"));
        Assert.Single(actions, "invitation.opened");
        Assert.Single(actions, "invitation.accepted");
        Assert.Single(actions, "invitation.sent");
    }

    [Fact]
    public async Task An_expired_invitation_stays_in_the_attention_list_after_the_nightly_job()
    {
        var (company, email, token) = await host.InviteOwnerAsync();
        await SqlAsync($"UPDATE invitations SET expires_at = now() - interval '1 minute' WHERE company_id = {company}");
        await using (var scope = host.Host.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<ExpireInvitationsJob>().RunAsync(Ct);
        Assert.Equal("Expired", await StateAsync(token));
        using var platform = await host.LoginAsync("andres@nexogestion.app");
        var items = await platform.GetFromJsonAsync<JsonElement>("/api/v1/platform/attention", Ct);
        var item = items.EnumerateArray().Single(i => i.GetProperty("type").GetString() == "invitations");
        Assert.Contains("Taller " + email.Split('-', '@')[1], item.GetProperty("detail").GetString());
    }

    /// <summary>Mediodía de Ecuador de hoy.</summary>
    private static DateTimeOffset Noon() => new(DateTime.UtcNow.Date.AddHours(17), TimeSpan.Zero);

    private async Task RemindAsync(DateTimeOffset at)
    {
        using var api = host.Factory.WithWebHostBuilder(b =>
        {
            host.Configure(b);
            b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(new Clock(at)));
        });
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<InvitationRemindersJob>().RunAsync(Ct);
    }

    private async Task<string> StateAsync(string token)
    {
        using var client = host.Client();
        var response = await client.PostAsJsonAsync("/api/v1/auth/invitations/open", new { token }, Ct);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("state").GetString()!;
    }

    private async Task SqlAsync(FormattableString sql)
    {
        await using var scope = host.Host.Services.CreateAsyncScope();
        await ((NexoDbContext)scope.ServiceProvider.GetRequiredService<ISystemDbContext>()).Database.ExecuteSqlInterpolatedAsync(sql, Ct);
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
