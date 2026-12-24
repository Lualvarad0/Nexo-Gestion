using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Nexo.Api.IntegrationTests;

[Collection("Cobros")]
public sealed class PlansTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(HttpClient Client, Guid Id)> CompanyAsync(string? plan = null)
    {
        var (client, _) = await factory.LoginAsync("sofia.ortega@nexogestion.app");
        var created = await client.PostAsJsonAsync("/api/v1/platform/companies", new
        {
            name = "Planes " + Guid.NewGuid().ToString("N")[..6], legalName = "Planes S.A.", slug = $"ws-pl-{Guid.NewGuid():N}"[..20], contactName = "Ana Paz",
            contactEmail = "ana@ejemplo.test", country = "Ecuador", plan, inventoryMode = "OwnLocations",
        }, Ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(Ct));
        return (client, (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid());
    }

    private static Task<HttpResponseMessage> Assign(HttpClient client, Guid id, object body) =>
        client.PutAsJsonAsync($"/api/v1/platform/companies/{id}/subscription", body, Ct);

    [Fact]
    public async Task A_company_without_a_plan_cannot_be_activated_until_one_is_assigned_with_a_reason()
    {
        var (client, id) = await CompanyAsync();
        var url = $"/api/v1/platform/companies/{id}";
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(url + "/activate", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(url + "/owner-invitation", new { fullName = "Ana Paz", email = "ana@ejemplo.test", role = "CompanyOwner" }, Ct)).StatusCode);

        var missing = await Assign(client, id, new { plan = "Professional", payment = "Courtesy", reason = "  " });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Contains("motivo", await missing.Content.ReadAsStringAsync(Ct), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.BadRequest, (await Assign(client, id, new { plan = "Professional", payment = "Courtesy", until = "2020-01-01", reason = "Piloto" })).StatusCode);

        var until = TestDates.InDays(90);
        var assigned = await Assign(client, id, new { plan = "Professional", payment = "Courtesy", until, atEnd = "MoveToBasic", reason = "Piloto" });
        assigned.EnsureSuccessStatusCode();
        var terms = (await assigned.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("subscription");
        Assert.Equal("Courtesy", terms.GetProperty("payment").GetString());
        Assert.Equal("MoveToBasic", terms.GetProperty("atEnd").GetString());
        Assert.True((await client.PostAsync(url + "/activate", null, Ct)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task Paid_can_only_be_chosen_while_billing_is_on_and_courtesies_never_count_as_income()
    {
        var (client, id) = await CompanyAsync("Enterprise");
        async Task<JsonElement> Billing() => await client.GetFromJsonAsync<JsonElement>("/api/v1/platform/plans/billing", Ct);
        var paid = new { plan = "Enterprise", payment = "Paid", reason = "Firmó contrato" };
        (await client.PostAsync($"/api/v1/platform/companies/{id}/activate", null, Ct)).EnsureSuccessStatusCode();
        var before = await Billing();
        Assert.False(before.GetProperty("active").GetBoolean());
        Assert.Equal(0, before.GetProperty("collected").GetDecimal());
        var refused = await Assign(client, id, paid);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("desactivados", await refused.Content.ReadAsStringAsync(Ct));

        (await client.PutAsJsonAsync("/api/v1/platform/plans/billing", new { active = true }, Ct)).EnsureSuccessStatusCode();
        try
        {
            (await Assign(client, id, paid)).EnsureSuccessStatusCode();
            var after = await Billing();
            Assert.Equal(0, after.GetProperty("collected").GetDecimal());
            Assert.Equal(before.GetProperty("expected").GetDecimal() + 89, after.GetProperty("expected").GetDecimal());
            (await Assign(client, id, new { plan = "Enterprise", payment = "Courtesy", reason = "Compensación" })).EnsureSuccessStatusCode();
            Assert.Equal(before.GetProperty("expected").GetDecimal(), (await Billing()).GetProperty("expected").GetDecimal());
        }
        finally { (await client.PutAsJsonAsync("/api/v1/platform/plans/billing", new { active = false }, Ct)).EnsureSuccessStatusCode(); }
    }
}
