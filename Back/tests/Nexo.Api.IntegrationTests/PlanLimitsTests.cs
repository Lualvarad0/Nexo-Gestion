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
[Collection("Cobros")]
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
        using var technician = await host.ActivateMemberAsync(owner);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/v1/visits", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await technician.GetAsync("/api/clientes/exportar", Ct)).StatusCode);

        await Assign(platform, company, new { plan = "Basic", payment = "Courtesy", reason = "Empieza por lo básico" });
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/v1/visits", Ct)).StatusCode);
        using var again = await host.LoginAsync(email, ActivationHost.Password);
        var session = await again.GetFromJsonAsync<JsonElement>("/api/v1/auth/session", Ct);
        var permissions = session.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!.Split('.')[0]).ToHashSet();
        Assert.DoesNotContain("Tools", permissions);
        Assert.Contains("Inventory", permissions);
        Assert.DoesNotContain("Visits", permissions);
        Assert.Contains("Service", permissions);
        Assert.DoesNotContain("WhatsApp", session.GetProperty("workspace").GetProperty("features").EnumerateArray().Select(f => f.GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, (await again.PostAsync("/api/v1/whatsapp/connect", null, Ct)).StatusCode);

        await Assign(platform, company, new { plan = "Enterprise", payment = "Courtesy", reason = "Creció" });
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/v1/visits", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await technician.GetAsync("/api/clientes/exportar", Ct)).StatusCode);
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
    public async Task The_owner_sees_the_plan_its_usage_and_no_payment_data()
    {
        var (company, _, owner, _) = await host.ActivateOwnerAsync();
        using var platform = await host.LoginAsync("andres@nexogestion.app");
        using var technician = await host.ActivateMemberAsync(owner);
        await Assign(platform, company, new { plan = "Professional", payment = "Courtesy", until = TestDates.InDays(90), atEnd = "NotifyMe", reason = "Empresa piloto" });
        Assert.Equal(HttpStatusCode.Forbidden, (await technician.GetAsync("/api/v1/settings/plan", Ct)).StatusCode);
        var text = await owner.GetStringAsync("/api/v1/settings/plan", Ct);
        Assert.DoesNotContain("piloto", text);
        Assert.DoesNotContain("price", text, StringComparison.OrdinalIgnoreCase);
        var plan = JsonDocument.Parse(text).RootElement;
        Assert.Equal("Profesional", plan.GetProperty("name").GetString());
        Assert.Equal("Courtesy", plan.GetProperty("payment").GetString());
        Assert.Equal(TestDates.InDays(90), plan.GetProperty("until").GetString());
        var users = plan.GetProperty("usage").EnumerateArray().Single(u => u.GetProperty("key").GetString() == "users");
        Assert.Equal((2, 12), (users.GetProperty("used").GetInt32(), users.GetProperty("limit").GetInt32()));
        Assert.Equal(7, plan.GetProperty("modules").EnumerateArray().Count(m => m.GetProperty("included").GetBoolean()));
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

    [Fact]
    public async Task Plans_are_created_and_edited_and_the_price_waits_thirty_days_only_when_billing_is_on()
    {
        var (company, email, owner, _) = await host.ActivateOwnerAsync();
        using var platform = await host.LoginAsync("andres@nexogestion.app");
        var name = "Taller " + Guid.NewGuid().ToString("N")[..6];
        object Body(decimal monthly, string? otherName = null, string color = "#0891b2") => new
        {
            name = otherName ?? name, tagline = "Para probar", color, monthlyPrice = monthly, yearlyPrice = monthly * 10, maxUsers = 6, maxBranches = 2, storageGb = 10,
            ordersPerMonth = (int?)null, supportHours = 12, modules = new[] { "Sales", "Service", "FullExport" },
        };
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync("/api/v1/platform/plans", Body(25), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await platform.PostAsJsonAsync("/api/v1/platform/plans", Body(25, color: "rojo"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await platform.PostAsJsonAsync("/api/v1/platform/plans", Body(25, "básico"), Ct)).StatusCode);
        var created = await platform.PostAsJsonAsync("/api/v1/platform/plans", Body(25), Ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(Ct));
        var key = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("key").GetString()!;
        async Task<JsonElement> Save(decimal monthly)
        {
            var saved = await platform.PutAsJsonAsync("/api/v1/platform/plans/" + key, Body(monthly), Ct);
            Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
            return await saved.Content.ReadFromJsonAsync<JsonElement>(Ct);
        }

        Assert.Equal(30, (await Save(30)).GetProperty("monthlyPrice").GetDecimal());
        (await platform.PutAsJsonAsync("/api/v1/platform/plans/billing", new { active = true }, Ct)).EnsureSuccessStatusCode();
        try
        {
            await Assign(platform, company, new { plan = key, payment = "Paid", reason = "Contrató" });
            var mails = host.Mail.To(email).Count;
            var announced = await Save(45);
            Assert.Equal(30, announced.GetProperty("monthlyPrice").GetDecimal());
            Assert.Equal(45, announced.GetProperty("nextMonthlyPrice").GetDecimal());
            Assert.Equal(mails + 1, host.Mail.To(email).Count);
            Assert.Contains("$45", JsonSerializer.Serialize(host.Mail.To(email)[^1], NexoApiFactory.Json));
            // Guardar otra vez lo mismo no vuelve a avisar ni corre la fecha.
            Assert.Equal(announced.GetProperty("nextPriceAt").GetDateTimeOffset(), (await Save(45)).GetProperty("nextPriceAt").GetDateTimeOffset(), TimeSpan.FromMilliseconds(1));
            Assert.Equal(mails + 1, host.Mail.To(email).Count);
        }
        finally { (await platform.PutAsJsonAsync("/api/v1/platform/plans/billing", new { active = false }, Ct)).EnsureSuccessStatusCode(); }

        await RunRules();
        async Task<decimal> Price() => (await platform.GetFromJsonAsync<JsonElement>("/api/v1/platform/plans", Ct)).EnumerateArray()
            .Single(p => p.GetProperty("key").GetString() == key).GetProperty("monthlyPrice").GetDecimal();
        Assert.Equal(30, await Price());
        await Sql($"UPDATE plans SET next_price_at = now() - interval '1 minute' WHERE key = {key}");
        await RunRules();
        Assert.Equal(45, await Price());

        var history = await platform.GetFromJsonAsync<JsonElement>($"/api/v1/platform/companies/{company}/plan-history", Ct);
        Assert.Equal("Contrató", history[0].GetProperty("reason").GetString());
        Assert.NotEqual(0, history[0].GetProperty("changes").GetArrayLength());
        owner.Dispose();
    }

    [Fact]
    public async Task The_grace_can_be_changed_or_removed()
    {
        using var platform = await host.LoginAsync("andres@nexogestion.app");
        async Task<HttpResponseMessage> Set(int users, int days) => await platform.PutAsJsonAsync("/api/v1/platform/plans/grace", new { users, days }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, (await Set(2, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Set(-1, 15)).StatusCode);
        try
        {
            var (company, _, owner, _) = await host.ActivateOwnerAsync();
            await Assign(platform, company, new { plan = "Basic", payment = "Courtesy", reason = "Piloto" });
            (await Set(0, 15)).EnsureSuccessStatusCode();
            var options = await owner.GetFromJsonAsync<JsonElement>("/api/v1/team/options", Ct);
            Assert.Equal(3, options.GetProperty("quota").GetProperty("remaining").GetInt32());
            (await Set(5, 10)).EnsureSuccessStatusCode();
            options = await owner.GetFromJsonAsync<JsonElement>("/api/v1/team/options", Ct);
            Assert.Equal(8, options.GetProperty("quota").GetProperty("remaining").GetInt32());
            owner.Dispose();
        }
        finally { (await Set(2, 15)).EnsureSuccessStatusCode(); }
    }
}
