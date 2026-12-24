using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Nexo.Api.IntegrationTests;

public sealed class VisitTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static async Task<JsonElement> VisitAsync(HttpClient client, Guid id) => await client.GetFromJsonAsync<JsonElement>($"/api/v1/visits/{id}", Ct);

    [Fact]
    public async Task Supervisor_assigns_a_visit_and_the_technician_closes_it_from_his_phone()
    {
        var (supervisor, _) = await factory.LoginAsync("dtorres@tecnosur.ec");
        var options = await supervisor.GetFromJsonAsync<JsonElement>("/api/v1/visits/options", Ct);
        var customer = options.GetProperty("customers").EnumerateArray().First(c => c.GetProperty("idNumber").GetString() == "0990012345001");
        var andrea = options.GetProperty("people").EnumerateArray().First(p => p.GetProperty("name").GetString() == "Andrea Bajaña").GetProperty("id").GetGuid();

        var created = await supervisor.PostAsJsonAsync("/api/v1/visits", new
        {
            customerId = customer.GetProperty("id").GetGuid(), reason = "Revisión de UPS del área de rayos X", assignedUserId = andrea,
            date = TestDates.InDays(20), time = "09:30",
        }, Ct);
        created.EnsureSuccessStatusCode();
        var id = await created.Content.ReadFromJsonAsync<Guid>(Ct);
        var visit = await VisitAsync(supervisor, id);
        Assert.Equal("Samborondón", visit.GetProperty("city").GetString());
        Assert.Equal("Guayas", visit.GetProperty("province").GetString());

        // La técnica no tiene el módulo de visitas, pero ve y cierra las que tiene asignadas.
        var (tech, _) = await factory.LoginAsync("abajana@tecnosur.ec");
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync("/api/v1/visits", Ct)).StatusCode);
        var mine = await tech.GetFromJsonAsync<JsonElement>("/api/v1/visits/mine", Ct);
        Assert.Contains(mine.EnumerateArray(), v => v.GetProperty("id").GetGuid() == id);

        Assert.Equal(HttpStatusCode.NoContent, (await tech.PostAsync($"/api/v1/visits/{id}/start", null, Ct)).StatusCode);
        var noResult = await tech.PostAsJsonAsync($"/api/v1/visits/{id}/complete", new { result = "" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, noResult.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await tech.PostAsJsonAsync($"/api/v1/visits/{id}/attachments", new { fileName = "ups-rayos-x.jpg" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await tech.PostAsJsonAsync($"/api/v1/visits/{id}/complete",
            new { result = "Se cambiaron baterías del UPS.", nextAction = "Cotizar segundo UPS", note = "Piden visita trimestral" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await tech.PostAsJsonAsync($"/api/v1/visits/{id}/follow-ups",
            new { description = "Cotizar segundo UPS para rayos X", dueOn = TestDates.InDays(26) }, Ct)).StatusCode);

        visit = await VisitAsync(supervisor, id);
        Assert.Equal("Done", visit.GetProperty("status").GetString());
        Assert.Equal("Cotizar segundo UPS", visit.GetProperty("nextAction").GetString());
        Assert.Single(visit.GetProperty("attachments").EnumerateArray());
        var followUps = await supervisor.GetFromJsonAsync<JsonElement>("/api/v1/customers/follow-ups", Ct);
        Assert.Contains(followUps.EnumerateArray(), f => f.GetProperty("origin").GetString() == $"Visita {visit.GetProperty("code").GetString()}");
    }

    [Fact]
    public async Task Visit_keeps_the_type_reason_and_selected_branch_address()
    {
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var options = await owner.GetFromJsonAsync<JsonElement>("/api/v1/visits/options", Ct);
        var branch = options.GetProperty("places").EnumerateArray().First().GetProperty("id").GetGuid();
        var customer = options.GetProperty("customers").EnumerateArray().First().GetProperty("id").GetGuid();
        var assignee = options.GetProperty("people").EnumerateArray().First().GetProperty("id").GetGuid();
        var created = await owner.PostAsJsonAsync("/api/v1/visits", new
        {
            customerId = customer, assignedUserId = assignee, reason = "Instalar el equipo", visitType = "Instalación",
            placeType = "Branch", branchId = branch, address = "Taller central", date = TestDates.InDays(31), time = "10:00",
        }, Ct);
        created.EnsureSuccessStatusCode();
        var visit = await VisitAsync(owner, await created.Content.ReadFromJsonAsync<Guid>(Ct));
        Assert.Equal("Taller central", visit.GetProperty("address").GetString());
        Assert.Equal("Instalación", visit.GetProperty("visitType").GetString());
        Assert.Equal("Instalar el equipo", visit.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Others_cannot_close_a_visit_that_is_not_theirs_and_rescheduling_keeps_it_open()
    {
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var visits = await owner.GetFromJsonAsync<JsonElement>("/api/v1/visits?openOnly=true", Ct);
        var byron = visits.EnumerateArray().First(v => v.GetProperty("code").GetString() == "V-315").GetProperty("id").GetGuid();

        var (tech, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.PostAsync($"/api/v1/visits/{byron}/start", null, Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync($"/api/v1/visits/{byron}/reschedule",
            new { date = TestDates.InDays(21), time = "10:00", reason = "Cliente pidió otro día" }, Ct)).StatusCode);
        var visit = await VisitAsync(owner, byron);
        Assert.Equal("Rescheduled", visit.GetProperty("status").GetString());
        Assert.Equal(TestDates.InDays(21), visit.GetProperty("date").GetString());

        var summary = await owner.GetFromJsonAsync<JsonElement>("/api/v1/visits/summary", Ct);
        Assert.Contains("Daule", summary.GetProperty("outsideCities").EnumerateArray().Select(c => c.GetString()));
    }
}
