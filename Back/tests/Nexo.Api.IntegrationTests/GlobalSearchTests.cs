using System.Net.Http.Json;
using System.Text.Json;

namespace Nexo.Api.IntegrationTests;

public sealed class GlobalSearchTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Finds_exact_order_and_clinic_by_unaccented_name_and_phone()
    {
        var (tech, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var order = await tech.GetFromJsonAsync<JsonElement>("/api/busqueda?q=ST-1042&tipo=todo", Ct);
        var exact = Assert.Single(order.GetProperty("items").EnumerateArray(), hit =>
            hit.TryGetProperty("exact", out var match) && match.GetString() == "Código");
        Assert.StartsWith("ST-1042", exact.GetProperty("title").GetString());
        Assert.True(order.GetProperty("totals").GetProperty("ordenes").GetInt32() > 0);

        foreach (var query in new[] { "clinica", "04 500 8800", "+59345008800" })
        {
            var result = await tech.GetFromJsonAsync<JsonElement>($"/api/busqueda?q={Uri.EscapeDataString(query)}&tipo=todo", Ct);
            Assert.Contains(result.GetProperty("items").EnumerateArray(), hit =>
                hit.GetProperty("group").GetString() == "clientes" && hit.GetProperty("title").GetString() == "Clínica Santa Lucía" &&
                (query == "clinica" || hit.GetProperty("exact").GetString() == "Teléfono"));
        }
    }

    [Fact]
    public async Task Results_never_cross_workspaces()
    {
        var (_, auth) = await factory.LoginAsync("carla.mendoza@tecnosur.ec");
        var climatec = auth.Session.Workspaces.Single(w => w.Slug == "ws-climatec");
        var (other, _) = await factory.LoginAsync("carla.mendoza@tecnosur.ec", climatec.Id);
        var result = await other.GetFromJsonAsync<JsonElement>("/api/busqueda?q=0990012345001&tipo=todo", Ct);

        Assert.DoesNotContain(result.GetProperty("items").EnumerateArray(), hit =>
            hit.GetProperty("title").GetString() == "Clínica Santa Lucía");
    }
}
