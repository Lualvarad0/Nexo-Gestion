using System.Net.Http.Json;
using Nexo.Application.Customers;

namespace Nexo.Api.IntegrationTests;

public sealed class CustomerVerificationTests(NexoApiFactory factory)
{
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
