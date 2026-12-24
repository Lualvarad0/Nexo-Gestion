using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Nexo.Api.IntegrationTests;

/// <summary>La API aplica los mismos límites de fecha que el selector de la web.</summary>
public sealed class DateLimitTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task RejectedAsync(HttpResponseMessage response, string message)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("date.limit", problem.GetProperty("code").GetString());
        Assert.StartsWith(message, problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Future_only_fields_reject_past_and_too_distant_dates()
    {
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var options = await owner.GetFromJsonAsync<JsonElement>("/api/v1/visits/options", Ct);
        var customer = options.GetProperty("customers").EnumerateArray().First().GetProperty("id").GetGuid();
        var person = options.GetProperty("people").EnumerateArray().First().GetProperty("id").GetGuid();

        Task<HttpResponseMessage> FollowUp(string dueOn) => owner.PostAsJsonAsync("/api/v1/customers/follow-ups",
            new { customerId = customer, description = "Llamar", responsibleId = person, dueOn }, Ct);
        await RejectedAsync(await FollowUp(TestDates.InDays(-1)), "No puede ser una fecha pasada");
        await RejectedAsync(await FollowUp(TestDates.InDays(100)), "La fecha máxima es");
        Assert.True((await FollowUp(TestDates.InDays(0))).IsSuccessStatusCode);

        await RejectedAsync(await owner.PostAsJsonAsync("/api/v1/customer-orders", new
        {
            customerId = customer, requiredOn = TestDates.InDays(200), reserve = false, lines = new[] { new { productId = Guid.NewGuid(), quantity = 1 } },
        }, Ct), "La fecha máxima es");
    }

    [Fact]
    public async Task Past_only_fields_reject_future_dates()
    {
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        Task<HttpResponseMessage> Birth(string birthDate) => owner.PutAsJsonAsync("/api/v1/profile",
            new { fullName = "Hernán Mendoza", city = "Guayaquil", emailNotifications = true, birthDate }, Ct);
        await RejectedAsync(await Birth(TestDates.InDays(1)), "No puede ser una fecha futura");
        await RejectedAsync(await Birth("1901-01-01"), "La fecha mínima es");

        await RejectedAsync(await owner.PostAsJsonAsync("/api/inventario/entradas", new
        {
            fecha = TestDates.InDays(1), lineas = new[] { new { articuloId = Guid.NewGuid(), cantidad = 1, costoUnitario = 1 } },
        }, Ct), "No puede ser una fecha futura");
    }

    [Fact]
    public async Task Report_filters_go_from_2020_to_today()
    {
        var (admin, _) = await factory.LoginAsync("andres@nexogestion.app");
        await RejectedAsync(await admin.GetAsync("/api/plataforma/auditoria?desde=2019-12-31", Ct), "La fecha mínima es 01/01/2020");
        await RejectedAsync(await admin.GetAsync($"/api/plataforma/auditoria/exportar?hasta={TestDates.InDays(1)}", Ct), "No puede ser una fecha futura");
        (await admin.GetAsync("/api/plataforma/auditoria?desde=2020-01-01", Ct)).EnsureSuccessStatusCode();
    }
}
