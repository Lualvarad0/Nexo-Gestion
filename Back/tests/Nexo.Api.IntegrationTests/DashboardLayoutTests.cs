using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Nexo.Api.IntegrationTests;

public sealed class DashboardLayoutTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private const string Url = "/api/perfil/tableros/auditoria";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_panel_keeps_its_own_layout()
    {
        const string platform = "/api/perfil/tableros/plataforma";
        var (admin, _) = await factory.LoginAsync("andres@nexogestion.app");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync(platform, new { order = new[] { "mrr", "kpi" }, hidden = new[] { "sop" }, widths = new { mrr = 12, fun = 8 } }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(platform, new { order = new[] { "integ" } }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(platform, new { widths = new { sop = 12 } }, Ct)).StatusCode);
        Assert.Equal("mrr", (await admin.GetFromJsonAsync<JsonElement>(platform, Ct)).GetProperty("order")[0].GetString());
        Assert.Equal(0, (await admin.GetFromJsonAsync<JsonElement>(Url, Ct)).GetProperty("order").GetArrayLength());
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(platform, Ct)).StatusCode);
        Assert.Equal(0, (await admin.GetFromJsonAsync<JsonElement>(platform, Ct)).GetProperty("order").GetArrayLength());
    }

    [Fact]
    public async Task Layout_is_saved_per_user_validated_and_can_be_restored()
    {
        var (admin, _) = await factory.LoginAsync("sofia.ortega@nexogestion.app");
        Task<HttpResponseMessage> Save(object layout) => admin.PutAsJsonAsync(Url, layout, Ct);
        Assert.Equal(HttpStatusCode.NoContent, (await Save(new { order = new[] { "log", "kpi" }, hidden = new[] { "who" }, widths = new { days = 12 } })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Save(new { order = new[] { "sec", "kpi" }, hidden = new[] { "who" }, widths = new { days = 12 } })).StatusCode);

        var (sameUser, _) = await factory.LoginAsync("sofia.ortega@nexogestion.app");
        var saved = await sameUser.GetFromJsonAsync<JsonElement>(Url, Ct);
        Assert.Equal("sec", saved.GetProperty("order")[0].GetString());
        Assert.Equal("who", saved.GetProperty("hidden")[0].GetString());
        Assert.Equal(12, saved.GetProperty("widths").GetProperty("days").GetInt32());

        var (other, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        Assert.Equal(0, (await other.GetFromJsonAsync<JsonElement>(Url, Ct)).GetProperty("order").GetArrayLength());

        Assert.Equal(HttpStatusCode.BadRequest, (await Save(new { order = new[] { "inventado" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(new { order = new[] { "kpi", "kpi" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(new { widths = new { days = 5 } })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/perfil/tableros/otro", Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(Url, Ct)).StatusCode);
        Assert.Equal(0, (await admin.GetFromJsonAsync<JsonElement>(Url, Ct)).GetProperty("order").GetArrayLength());
    }
}
