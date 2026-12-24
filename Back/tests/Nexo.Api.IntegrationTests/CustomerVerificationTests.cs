using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Application.Common;
using Nexo.Domain.Service;
using Nexo.Application.Customers;

namespace Nexo.Api.IntegrationTests;

public sealed class CustomerVerificationTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    [Fact]
    public async Task Consent_refusal_is_audited_once_and_profile_can_change_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var (client, auth) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ISystemDbContext>();
        var order = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Number == 1036, ct);
        var url = $"/api/v1/customers/{order.CustomerId}/whatsapp-consent";
        var no = new { orderId = order.Id, accepted = false };
        var mismatch = await client.PostAsJsonAsync(url, new { orderId = Guid.NewGuid(), accepted = true }, ct);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, mismatch.StatusCode);
        (await client.PostAsJsonAsync(url, no, ct)).EnsureSuccessStatusCode();
        var retry = await client.PostAsJsonAsync(url, new { orderId = order.Id, accepted = true }, ct);
        Assert.Equal(System.Net.HttpStatusCode.Conflict, retry.StatusCode);
        var c = await db.Customers.AsNoTracking().SingleAsync(x => x.Id == order.CustomerId, ct);
        Assert.False(c.AcceptsWhatsApp);
        Assert.NotNull(c.WhatsAppConsentAt);
        Assert.Equal(auth.Session.User.Id, c.WhatsAppConsentBy);
        c.SetPreferences(true, true, auth.Session.User.Id, DateTimeOffset.UtcNow);
        Assert.True(c.AcceptsWhatsApp);
        Assert.True(c.PrefersCall);
        Assert.Equal(OrderNotice.QuoteRecipientKey("0991234567", null),
            OrderNotice.QuoteRecipientKey("+593991234567", "example@example.test"));
    }

    [Fact]
    public async Task Quick_customer_preserves_contact_when_completing_invoicing_fields()
    {
        var ct = TestContext.Current.CancellationToken;
        var (client, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        const string root = "/api/v1/customers";
        var created = await client.PostAsJsonAsync(root + "/quick",
            new QuickCustomer(false, "Persona QA", "0991234567", ""), ct);
        created.EnsureSuccessStatusCode();
        var saved = await created.Content.ReadFromJsonAsync<ProfileSaved>(ct);
        Assert.True(saved!.Incomplete);
        var url = $"{root}/{saved.Id}";
        var missing = await client.GetFromJsonAsync<MissingFields>(url + "/missing", NexoApiFactory.Json, ct);
        Assert.True(missing!.Number && missing.Email && missing.Address);
        Assert.False(missing.Name || missing.Mobile);
        var result = await client.PostAsJsonAsync(url + "/missing", new
        {
            type = "Cedula", number = "0912345675", address = "Av. Principal", email = "cliente@example.test",
            mobile = "0990000000", name = "No reemplazar",
        }, ct);
        result.EnsureSuccessStatusCode();
        var profile = await client.GetFromJsonAsync<ProfileData>(url + "/profile", NexoApiFactory.Json, ct);
        Assert.Equal("+593991234567", profile!.Mobile);
        Assert.Equal("Persona", profile.FirstNames);
        Assert.Equal("Av. Principal", profile.Main.Address);
        Assert.False((await result.Content.ReadFromJsonAsync<ProfileSaved>(ct))!.Incomplete);
    }

    [Fact]
    public async Task Verification_distinguishes_warnings_and_excludes_current_customer()
    {
        var ct = TestContext.Current.CancellationToken;
        var (client, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        const string route = "/api/clientes/verificar?tipo=";
        var warning = await client.GetFromJsonAsync<CustomerVerification>(route + "Ruc&numero=0992345674001", ct);
        Assert.True(warning!.Valida && warning.Advertencia);
        var invalid = await client.GetFromJsonAsync<CustomerVerification>(route + "Cedula&numero=0912345674", ct);
        Assert.False(invalid!.Valida);
        const string query = route + "Cedula&numero=0923456781";
        var found = await client.GetFromJsonAsync<CustomerVerification>(query, ct);
        var match = Assert.Single(found!.Duplicados);
        var edit = await client.GetFromJsonAsync<CustomerVerification>(query + "&excluir=" + match.Id, ct);
        Assert.Empty(edit!.Duplicados);
    }
}
