using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Application.Common;
using Nexo.Infrastructure.Persistence;
using Nexo.Infrastructure.Services;

namespace Nexo.Api.IntegrationTests;

/// <summary>El plan se aplica de verdad: módulos, cupos con gracia y vencimientos.</summary>
public sealed class PlanLimitsTests(ActivationHost host) : IClassFixture<ActivationHost>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task Assign(HttpClient platform, Guid company, object body)
    {
        var response = await platform.PutAsJsonAsync($"/api/v1/platform/companies/{company}/subscription", body, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task Sql(FormattableString sql)
    {
        using var scope = host.Host.Services.CreateScope();
        await ((NexoDbContext)scope.ServiceProvider.GetRequiredService<ISystemDbContext>()).Database.ExecuteSqlInterpolatedAsync(sql, Ct);
    }

    private async Task RunRules()
    {
        using var scope = host.Host.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PlanRulesJob>().RunAsync(Ct);
    }

    private static async Task<JsonElement> Company(HttpClient platform, Guid id) => await platform.GetFromJsonAsync<JsonElement>($"/api/v1/platform/companies/{id}", Ct);

    private static async Task<JsonElement[]> Attention(HttpClient platform, Guid id) =>
        [.. (await platform.GetFromJsonAsync<JsonElement>("/api/v1/platform/attention", Ct)).EnumerateArray()
            .Where(i => i.GetProperty("targetId").ValueKind == JsonValueKind.String && i.GetProperty("targetId").GetGuid() == id)];

    [Fact]
    public async Task Modules_outside_the_plan_disappear_and_come_back_with_a_bigger_one()
    {
        var (company, email, owner, _) = await host.ActivateOwnerAsync();
        using var platform = await host.LoginAsync("andres@nexogestion.app");
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/v1/visits", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/clientes/exportar", Ct)).StatusCode);

        await Assign(platform, company, new { plan = "Basic", payment = "Courtesy", reason = "Empieza por lo básico" });
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/v1/visits", Ct)).StatusCode);
        using var again = await host.LoginAsync(email, ActivationHost.Password);
        var session = await again.GetFromJsonAsync<JsonElement>("/api/v1/auth/session", Ct);
        var permissions = session.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!.Split('.')[0]).ToHashSet();
        Assert.DoesNotContain("Inventory", permissions);
        Assert.DoesNotContain("Visits", permissions);
        Assert.Contains("Service", permissions);
        Assert.DoesNotContain("WhatsApp", session.GetProperty("workspace").GetProperty("features").EnumerateArray().Select(f => f.GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, (await again.PostAsync("/api/v1/whatsapp/connect", null, Ct)).StatusCode);

        await Assign(platform, company, new { plan = "Enterprise", payment = "Courtesy", reason = "Creció" });
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/v1/visits", Ct)).StatusCode);
        var mail = host.Mail.To(email)[^1];
        Assert.Contains("Empresarial", JsonSerializer.Serialize(mail, NexoApiFactory.Json));
        Assert.DoesNotContain("Creció", JsonSerializer.Serialize(mail));
        owner.Dispose();
    }

    [Fact]
    public async Task Passing_the_limit_opens_a_grace_and_when_it_ends_nobody_loses_access()
    {
        var (company, _, owner, _) = await host.ActivateOwnerAsync();
        using var platform = await host.LoginAsync("andres@nexogestion.app");
        await Assign(platform, company, new { plan = "Basic", payment = "Courtesy", reason = "Piloto" });
        var branch = (await owner.GetFromJsonAsync<JsonElement>("/api/v1/team/options", Ct)).GetProperty("branches")[0].GetProperty("id").GetGuid();
        async Task<HttpStatusCode> Invite(int people) => (await owner.PostAsJsonAsync("/api/v1/team/invitations", new
        {
            emails = Enumerable.Range(0, people).Select(_ => $"g-{Guid.NewGuid():N}@ejemplo.test"), role = "Technician", branchIds = new[] { branch },
        }, Ct)).StatusCode;
        async Task<string?> State() => (await Company(platform, company)).GetProperty("limitState").GetString();

        // Básico: 4 personas. El propietario es la primera.
        Assert.True((int)await Invite(3) < 300);
        Assert.Equal("AtLimit", await State());
        Assert.Equal(HttpStatusCode.Conflict, await Invite(3));
        Assert.True((int)await Invite(1) < 300);
        Assert.Equal("Grace", await State());
        Assert.Contains(await Attention(platform, company), i => i.GetProperty("type").GetString() == "capacity" && i.GetProperty("detail").GetString()!.Contains("gracia"));
        var decisions = await owner.GetFromJsonAsync<JsonElement>("/api/inicio/propietario/decisiones", Ct);
        Assert.Contains(decisions.EnumerateArray(), d => d.GetProperty("kind").GetString() == "plan" && d.GetProperty("title").GetString()!.StartsWith("Pasaste el límite", StringComparison.Ordinal));

        await Sql($"UPDATE companies SET subscription_grace_started_at = now() - interval '16 days' WHERE id = {company}");
        Assert.Equal("GraceEnded", await State());
        Assert.Equal(HttpStatusCode.Conflict, await Invite(1));
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/v1/team/options", Ct)).StatusCode);
        // La gracia no vuelve a empezar sola.
        await RunRules();
        Assert.Equal("GraceEnded", await State());
        await Assign(platform, company, new { plan = "Professional", payment = "Courtesy", reason = "Amplía" });
        Assert.Equal("Ok", await State());
        Assert.True((int)await Invite(1) < 300);
        owner.Dispose();
    }

    [Fact]
    public async Task Branches_beyond_the_plan_are_refused()
    {
        var (company, _, owner, _) = await host.ActivateOwnerAsync();
        using var platform = await host.LoginAsync("andres@nexogestion.app");
        async Task<HttpResponseMessage> Add() => await owner.PostAsJsonAsync("/api/v1/inventory/branches", new { name = "Norte " + Guid.NewGuid().ToString("N")[..4], city = "Quito", address = "Av. 1", isActive = true, createStore = false }, Ct);
        Assert.True((await Add()).IsSuccessStatusCode);
        Assert.True((await Add()).IsSuccessStatusCode);
        var refused = await Add();
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("3 sucursales", await refused.Content.ReadAsStringAsync(Ct));
        await Assign(platform, company, new { plan = "Enterprise", payment = "Courtesy", reason = "Amplía" });
        Assert.True((await Add()).IsSuccessStatusCode);
        owner.Dispose();
    }

    [Theory]
    [InlineData("Trial", "NotifyMe", "Professional", "Trial")]
    [InlineData("Courtesy", "NotifyMe", "Professional", "Courtesy")]
    [InlineData("Courtesy", "MoveToBasic", "Basic", "Courtesy")]
    [InlineData("Trial", "MoveToPaid", "Professional", "Trial")]
    public async Task When_a_courtesy_or_trial_ends_its_rule_is_followed(string payment, string atEnd, string plan, string paymentAfter)
    {
        var (company, email, owner, _) = await host.ActivateOwnerAsync();
        using var platform = await host.LoginAsync("andres@nexogestion.app");
        await Assign(platform, company, new { plan = "Professional", payment, until = payment == "Courtesy" ? TestDates.InDays(60) : null, atEnd, reason = "Piloto" });
        Assert.DoesNotContain(await Attention(platform, company), i => i.GetProperty("type").GetString() == "plan-ending");
        async Task EndsIn(int days)
        {
            var until = TestDates.Today.AddDays(days);
            await Sql($"UPDATE companies SET subscription_until = {until} WHERE id = {company}");
        }

        // Avisa 7 días antes en cortesía y 3 en prueba.
        var notice = payment == "Trial" ? 3 : 7;
        await EndsIn(notice + 1);
        Assert.DoesNotContain(await Attention(platform, company), i => i.GetProperty("type").GetString() == "plan-ending");
        await EndsIn(notice);
        Assert.Contains(await Attention(platform, company), i => i.GetProperty("type").GetString() == "plan-ending");
        await RunRules();
        Assert.Equal("Professional", (await Company(platform, company)).GetProperty("plan").GetString());

        await EndsIn(-1);
        var mails = host.Mail.To(email).Count;
        await RunRules();
        var after = await Company(platform, company);
        Assert.Equal(plan, after.GetProperty("plan").GetString());
        Assert.Equal(paymentAfter, after.GetProperty("subscription").GetProperty("payment").GetString());
        Assert.Equal(atEnd == "MoveToBasic" ? mails + 1 : mails, host.Mail.To(email).Count);
        Assert.Equal(atEnd == "NotifyMe", (await Attention(platform, company)).Any(i => i.GetProperty("type").GetString() == "plan-ending"));

        if (atEnd == "MoveToPaid")
        {
            (await platform.PutAsJsonAsync("/api/v1/platform/plans/billing", new { active = true }, Ct)).EnsureSuccessStatusCode();
            try { await RunRules(); }
            finally { (await platform.PutAsJsonAsync("/api/v1/platform/plans/billing", new { active = false }, Ct)).EnsureSuccessStatusCode(); }
            Assert.Equal("Paid", (await Company(platform, company)).GetProperty("subscription").GetProperty("payment").GetString());
        }
        owner.Dispose();
    }
}
