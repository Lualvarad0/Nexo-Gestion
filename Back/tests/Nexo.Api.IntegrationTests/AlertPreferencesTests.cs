using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Api.Identity;
using Nexo.Api.Modules;
using Nexo.Application.Common;
using Nexo.Application.Visits;
using Nexo.Domain.Identity;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Api.IntegrationTests;

public sealed class AlertPreferencesTests(ActivationHost host) : IClassFixture<ActivationHost>
{
    private const string Path = "/api/v1/profile/avisos";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static object Form(string email = "", bool push = false, bool mail = true, bool whatsApp = false, object? topics = null) => new
    {
        push, email = mail, whatsApp, emailAddress = email,
        topics = topics ?? new { lateOrders = new { push = true, email = false }, billing = new { push = false, email = false } },
    };

    [Fact]
    public async Task Preferences_are_saved_and_billing_mail_cannot_be_turned_off()
    {
        var (_, email, owner, _) = await host.ActivateOwnerAsync();
        using var session = owner;
        var before = await owner.GetFromJsonAsync<JsonElement>(Path, Ct);
        Assert.False(before.GetProperty("saved").GetBoolean());
        Assert.True(before.GetProperty("suggested").GetProperty("lateOrders").GetProperty("email").GetBoolean());

        var saved = await owner.PutAsJsonAsync(Path, Form(mail: false), Ct);
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
        var after = await owner.GetFromJsonAsync<JsonElement>(Path, Ct);
        Assert.True(after.GetProperty("saved").GetBoolean());
        Assert.False(after.GetProperty("email").GetBoolean());
        Assert.False(after.GetProperty("topics").GetProperty("lateOrders").GetProperty("email").GetBoolean());
        Assert.True(after.GetProperty("topics").GetProperty("billing").GetProperty("email").GetBoolean());
        Assert.Equal(email, after.GetProperty("emailAddress").GetString());

        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync(Path, Form(topics: new { otro = new { push = true, email = true } }), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync(Path, Form(whatsApp: true), Ct)).StatusCode);
    }

    [Fact]
    public async Task Another_address_only_receives_alerts_after_opening_its_link()
    {
        var (_, login, owner, _) = await host.ActivateOwnerAsync();
        using var session = owner;
        var other = $"administracion-{Guid.NewGuid():N}@ejemplo.test";
        var saved = await owner.PutAsJsonAsync(Path, Form(other), Ct);
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
        var pending = await owner.GetFromJsonAsync<JsonElement>(Path, Ct);
        Assert.Equal((login, other), (pending.GetProperty("emailAddress").GetString(), pending.GetProperty("pendingEmail").GetString()));
        Assert.Contains("/confirmar-correo/", host.Mail.To(other).Single().ActionUrl);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync(Path + "/reenviar", null, Ct)).StatusCode);

        using var anonymous = host.Client();
        async Task<HttpStatusCode> Confirm(string token) => (await anonymous.PostAsJsonAsync("/api/v1/auth/alert-email/confirm", new { token }, Ct)).StatusCode;
        Assert.Equal(HttpStatusCode.BadRequest, await Confirm("falso"));
        var token = host.Mail.Token(other);
        Assert.Equal(HttpStatusCode.OK, await Confirm(token));
        Assert.Equal(HttpStatusCode.BadRequest, await Confirm(token));
        var confirmed = await owner.GetFromJsonAsync<JsonElement>(Path, Ct);
        Assert.Equal(other, confirmed.GetProperty("emailAddress").GetString());
        Assert.Equal(JsonValueKind.Null, confirmed.GetProperty("pendingEmail").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync(Path, Form("no-es-un-correo"), Ct)).StatusCode);
    }

    [Fact]
    public async Task A_technician_only_sees_the_alerts_that_apply()
    {
        var (_, _, owner, _) = await host.ActivateOwnerAsync();
        using var ownerSession = owner;
        using var member = await host.ActivateMemberAsync(owner);
        var topics = (await member.GetFromJsonAsync<JsonElement>(Path, Ct)).GetProperty("topics").EnumerateObject().Select(t => t.Name).Order();
        Assert.Equal(["digest", "lateOrders"], topics);
    }

    [Fact]
    public async Task Alerts_and_the_digest_follow_the_saved_channels_and_are_not_repeated()
    {
        var clock = new Clock();
        using var api = host.Factory.WithWebHostBuilder(b =>
        {
            host.Configure(b);
            b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock));
        });
        using var scope = api.Services.CreateScope();
        var db = (NexoDbContext)scope.ServiceProvider.GetRequiredService<ISystemDbContext>();
        var owner = await db.Users.SingleAsync(u => u.Email == "hmendoza@tecnosur.ec", Ct);
        var company = await db.Memberships.Where(m => m.UserId == owner.Id && m.Role == CompanyRole.CompanyOwner).Select(m => m.CompanyId).FirstAsync(Ct);
        const string mailbox = "avisos-tecnosur@ejemplo.test";
        var row = UserAlertPreferences.Create(owner.Id);
        row.Change(false, true, false, new Dictionary<string, AlertTopic>
        {
            ["lateOrders"] = new(false, true), ["decisions"] = new(false, false), ["lowStock"] = new(false, true), ["digest"] = new(false, true),
        }, clock.GetUtcNow());
        row.RequestEmail(mailbox, "hash", clock.GetUtcNow());
        Assert.True(row.ConfirmEmail(clock.GetUtcNow()));
        db.AlertPreferences.Add(row);
        await db.SaveChangesAsync(Ct);
        try
        {
            async Task<bool> Alerts()
            {
                using var inner = api.Services.CreateScope();
                return await inner.ServiceProvider.GetRequiredService<AlertMessageRecipient>().SendAsync(company, owner.Id, Ct);
            }
            async Task<bool> Digest()
            {
                using var inner = api.Services.CreateScope();
                return await inner.ServiceProvider.GetRequiredService<PendingDigestRecipient>().SendAsync(company, owner.Id, Ct);
            }
            Assert.True(await Alerts());
            var alert = host.Mail.To(mailbox).Single();
            Assert.Contains(alert.Details, d => d.Label == "Stock");
            Assert.DoesNotContain(alert.Details, d => d.Label == "Presupuestos");
            Assert.False(await Alerts());

            Assert.False(await Digest());                       // 15:00: todavía no.
            clock.Now = clock.Now.AddHours(3).AddMinutes(5);    // 18:05
            Assert.True(await Digest());
            Assert.False(await Digest());
            Assert.Single(host.Mail.To(mailbox), m => m.Subject.StartsWith("Resumen diario", StringComparison.Ordinal));
        }
        finally
        {
            await db.AlertPreferences.Where(p => p.UserId == owner.Id).ExecuteDeleteAsync(Ct);
        }
    }

    [Theory]
    [InlineData("7/10", false)]
    [InlineData("8/10", true)]
    public void The_plan_is_only_announced_near_its_limit(string usage, bool expected) =>
        Assert.Equal(expected, AlertRules.Notable(new PendingItem("plan", "Plan", "", "", false, default, "", Decision: "plan", Version: usage)));

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(DateTimeOffset.UtcNow.UtcDateTime.Date.AddHours(20), TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
