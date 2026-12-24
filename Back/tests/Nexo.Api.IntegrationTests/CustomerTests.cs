using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Nexo.Api.IntegrationTests;

public sealed class CustomerTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Directory_filters_by_combined_classifications()
    {
        var (client, _) = await factory.LoginAsync("dtorres@tecnosur.ec");
        var distributors = await client.GetFromJsonAsync<JsonElement>("/api/v1/customers?relationship=Distribuidor&size=Large", Ct);
        Assert.Equal("Distribuidora El Ahorro", Assert.Single(distributors.EnumerateArray()).GetProperty("name").GetString());

        var segments = await client.GetFromJsonAsync<JsonElement>("/api/v1/customers/segments", Ct);
        Assert.Contains("Instalador aliado", segments.GetProperty("relationships").EnumerateArray().Select(r => r.GetString()));
    }

    [Fact]
    public async Task Create_edit_note_and_follow_up()
    {
        var (client, auth) = await factory.LoginAsync("kjaramillo@tecnosur.ec");
        var created = await client.PostAsJsonAsync("/api/v1/customers", new
        {
            name = "Comercial Andrade", idNumber = "0990000000001", personType = "Legal", size = "Medium", relationship = "Distribuidor",
            segment = "New", city = "Guayaquil", phone = "04 000 0000", email = "ventas@andrade.test",
        }, Ct);
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        var duplicate = await client.PostAsJsonAsync("/api/v1/customers", new
        {
            name = "Otro", idNumber = "0990000000001", personType = "Legal", size = "Small", relationship = "Cliente final", segment = "New",
        }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var badId = await client.PostAsJsonAsync("/api/v1/customers", new
        {
            name = "Sin cédula", idNumber = "123", personType = "Natural", size = "None", relationship = "Cliente final", segment = "New",
        }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, badId.StatusCode);

        // Una persona natural no tiene tamaño de empresa.
        var edited = await client.PutAsJsonAsync($"/api/v1/customers/{id}", new
        {
            name = "Comercial Andrade", idNumber = "0990000000001", personType = "Natural", size = "Large", relationship = "Cliente final", segment = "Regular",
        }, Ct);
        edited.EnsureSuccessStatusCode();
        Assert.Equal("None", (await edited.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("size").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync($"/api/v1/customers/{id}/notes", new { text = "Prefiere pagar por transferencia." }, Ct)).StatusCode);
        var followUp = await client.PostAsJsonAsync("/api/v1/customers/follow-ups", new
        {
            customerId = id, description = "Llamar para presentar catálogo", responsibleId = auth.Session.User.Id, dueOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2)),
        }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, followUp.StatusCode);

        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/v1/customers/{id}", Ct);
        Assert.Equal("Prefiere pagar por transferencia.", detail.GetProperty("notes")[0].GetProperty("text").GetString());
        var item = detail.GetProperty("followUps")[0];
        Assert.Equal("Pending", item.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/v1/customers/follow-ups/{item.GetProperty("id").GetGuid()}/complete", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Overdue_follow_ups_are_flagged_and_technician_has_no_access()
    {
        var (manager, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var followUps = await manager.GetFromJsonAsync<JsonElement>("/api/v1/customers/follow-ups?pendingOnly=true", Ct);
        Assert.Contains(followUps.EnumerateArray(), f => f.GetProperty("code").GetString() == "SG-103" && f.GetProperty("status").GetString() == "Overdue");

        var (tech, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync("/api/v1/customers", Ct)).StatusCode);
    }
}
