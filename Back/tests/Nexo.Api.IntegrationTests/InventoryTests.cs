using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Nexo.Api.IntegrationTests;

public sealed class InventoryTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static async Task<(JsonElement Products, JsonElement Locations)> OptionsAsync(HttpClient client)
    {
        var options = await client.GetFromJsonAsync<JsonElement>("/api/v1/inventory/options", Ct);
        return (options.GetProperty("products"), options.GetProperty("locations"));
    }

    private static Guid Id(JsonElement list, string property, string value) =>
        list.EnumerateArray().First(x => x.GetProperty(property).GetString() == value).GetProperty("id").GetGuid();

    private static async Task<int> StockAsync(HttpClient client, Guid productId, Guid locationId)
    {
        var rows = await client.GetFromJsonAsync<JsonElement>($"/api/v1/inventory/stock?locationId={locationId}", Ct);
        return rows.EnumerateArray().Where(r => r.GetProperty("productId").GetGuid() == productId)
            .Select(r => r.GetProperty("quantity").GetInt32()).FirstOrDefault();
    }

    [Fact]
    public async Task Entry_transfer_and_exit_keep_stock_and_kardex_consistent()
    {
        var (client, _) = await factory.LoginAsync("ploor@tecnosur.ec");
        var (products, locations) = await OptionsAsync(client);
        var laptop = Id(products, "code", "LEN-E14G5");
        var central = Id(locations, "name", "Bodega Central");
        var store = Id(locations, "name", "Tienda Daule");
        var before = await StockAsync(client, laptop, central);

        var entry = await client.PostAsJsonAsync("/api/v1/inventory/entries", new
        {
            locationId = central, origin = "Compra directa", document = "FAC-001-9988",
            lines = new[] { new { productId = laptop, quantity = 2, unitCost = 600m, serials = new[] { "NEW-LAP-01", "NEW-LAP-02" } } },
        }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, entry.StatusCode);
        Assert.Equal(before + 2, await StockAsync(client, laptop, central));

        var duplicated = await client.PostAsJsonAsync("/api/v1/inventory/entries", new
        {
            locationId = central, origin = "Compra directa",
            lines = new[] { new { productId = laptop, quantity = 1, serials = new[] { "NEW-LAP-01" } } },
        }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, duplicated.StatusCode);

        var transfer = await client.PostAsJsonAsync("/api/v1/inventory/transfers", new
        {
            productId = laptop, fromLocationId = central, toLocationId = store, quantity = 1, serials = new[] { "NEW-LAP-01" },
        }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, transfer.StatusCode);

        var tooMany = await client.PostAsJsonAsync("/api/v1/inventory/exits", new
        {
            productId = laptop, locationId = store, quantity = 99, reason = "Merma o daño",
        }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, tooMany.StatusCode);
        var problem = await tooMany.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.StartsWith("Solo hay", problem.GetProperty("detail").GetString());

        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/v1/inventory/products/{laptop}", Ct);
        Assert.Contains("NEW-LAP-02", detail.GetProperty("serialsInStock").EnumerateArray().Select(s => s.GetString()));
        var kinds = detail.GetProperty("movements").EnumerateArray().Select(m => m.GetProperty("type").GetString()).ToList();
        Assert.Contains("Entry", kinds);
        Assert.Contains("Transfer", kinds);
    }

    [Fact]
    public async Task Physical_count_adjusts_stock_only_when_approved()
    {
        var (counter, _) = await factory.LoginAsync("ploor@tecnosur.ec");
        var (products, locations) = await OptionsAsync(counter);
        var store = Id(locations, "name", "Tienda Samborondón");
        var router = Id(products, "code", "TPL-C6");
        var before = await StockAsync(counter, router, store);
        var pedro = (await counter.GetFromJsonAsync<JsonElement>("/api/v1/auth/session", Ct)).GetProperty("user").GetProperty("id").GetGuid();

        var started = await counter.PostAsJsonAsync("/api/v1/inventory/counts", new { locationId = store, counterUserId = pedro, blind = false }, Ct);
        started.EnsureSuccessStatusCode();
        var countId = await started.Content.ReadFromJsonAsync<Guid>(Ct);
        var count = await counter.GetFromJsonAsync<JsonElement>($"/api/v1/inventory/counts/{countId}", Ct);
        var lines = count.GetProperty("lines").EnumerateArray()
            .Select(l => new { productId = l.GetProperty("productId").GetGuid(), counted = (int?)l.GetProperty("expected").GetInt32(), explanation = (string?)null })
            .ToList();
        var routerLine = lines.FindIndex(l => l.productId == router);
        lines[routerLine] = new { productId = router, counted = (int?)(before - 1), explanation = (string?)null };
        Assert.Equal(HttpStatusCode.NoContent, (await counter.PutAsJsonAsync($"/api/v1/inventory/counts/{countId}/lines", new { lines }, Ct)).StatusCode);

        var unexplained = await counter.PostAsync($"/api/v1/inventory/counts/{countId}/submit", null, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, unexplained.StatusCode);
        lines[routerLine] = new { productId = router, counted = (int?)(before - 1), explanation = (string?)"Unidad dañada en exhibición" };
        await counter.PutAsJsonAsync($"/api/v1/inventory/counts/{countId}/lines", new { lines }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, (await counter.PostAsync($"/api/v1/inventory/counts/{countId}/submit", null, Ct)).StatusCode);

        // El rol Inventario no aprueba; el supervisor sí.
        Assert.Equal(HttpStatusCode.Forbidden, (await counter.PostAsync($"/api/v1/inventory/counts/{countId}/approve", null, Ct)).StatusCode);
        Assert.Equal(before, await StockAsync(counter, router, store));
        var (supervisor, _) = await factory.LoginAsync("dtorres@tecnosur.ec");
        Assert.Equal(HttpStatusCode.NoContent, (await supervisor.PostAsync($"/api/v1/inventory/counts/{countId}/approve", null, Ct)).StatusCode);
        Assert.Equal(before - 1, await StockAsync(counter, router, store));
    }

    [Fact]
    public async Task Service_parts_are_taken_from_stock_when_installed()
    {
        var (manager, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var (products, _) = await OptionsAsync(manager);
        var ram = Id(products, "code", "KNG-D4-8G");
        var before = (await manager.GetFromJsonAsync<JsonElement>($"/api/v1/inventory/products/{ram}", Ct)).GetProperty("total").GetInt32();

        var (tech, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var orders = await tech.GetFromJsonAsync<JsonElement>("/api/v1/service/orders?search=ST-1042", Ct);
        var orderId = orders[0].GetProperty("id").GetGuid();
        var added = await tech.PostAsJsonAsync($"/api/v1/service/orders/{orderId}/parts", new { productId = ram, quantity = 1 }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, added.StatusCode);
        async Task<int> TotalAsync() =>
            (await manager.GetFromJsonAsync<JsonElement>($"/api/v1/inventory/products/{ram}", Ct)).GetProperty("total").GetInt32();
        async Task<Guid> PendingAsync() => (await tech.GetFromJsonAsync<JsonElement>($"/api/v1/service/orders/{orderId}", Ct)).GetProperty("parts")
            .EnumerateArray().Single(p => !p.GetProperty("confirmed").GetBoolean() && !p.GetProperty("labor").GetBoolean()).GetProperty("id").GetGuid();
        async Task AdvanceAsync(HttpClient client, object body) => Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync($"/api/v1/service/orders/{orderId}/advance", body, Ct)).StatusCode);
        Task<HttpResponseMessage> InstallAsync(Guid line) =>
            tech.PostAsJsonAsync($"/api/v1/service/orders/{orderId}/parts", new { quantity = 0, step = line }, Ct);
        Assert.Equal(before, await TotalAsync()); // presupuestar no descuenta

        await AdvanceAsync(tech, new { status = "Diagnosing" });
        (await tech.PutAsJsonAsync($"/api/v1/service/orders/{orderId}/work", new { diagnosis = "Memoria dañada", workPerformed = "", serviceCost = 0 }, Ct)).EnsureSuccessStatusCode();
        await AdvanceAsync(tech, new { status = "PendingApproval" });
        await AdvanceAsync(tech, new { status = "Repairing", approve = true });
        Assert.Equal(HttpStatusCode.NoContent, (await InstallAsync(await PendingAsync())).StatusCode);
        var after = await manager.GetFromJsonAsync<JsonElement>($"/api/v1/inventory/products/{ram}", Ct);
        Assert.Equal(before - 1, after.GetProperty("total").GetInt32());
        Assert.Contains("ServiceUse", after.GetProperty("movements").EnumerateArray().Select(m => m.GetProperty("type").GetString()));

        // Más unidades de las que hay: se pueden cotizar, pero no instalar.
        var tooMany = await manager.PostAsJsonAsync($"/api/v1/service/orders/{orderId}/parts", new { productId = ram, quantity = 500 }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, tooMany.StatusCode);
        await AdvanceAsync(manager, new { status = "Repairing", approve = true });
        Assert.Equal(HttpStatusCode.Conflict, (await InstallAsync(await PendingAsync())).StatusCode);
        Assert.Equal(before - 1, await TotalAsync());
    }

    [Fact]
    public async Task Stock_summary_and_locations_are_isolated_per_company()
    {
        var (client, _) = await factory.LoginAsync("jparedes@climatec.ec");
        var branches = await client.GetFromJsonAsync<JsonElement>("/api/v1/inventory/branches", Ct);
        var names = branches.EnumerateArray().SelectMany(b => b.GetProperty("locations").EnumerateArray()).Select(l => l.GetProperty("name").GetString()).ToList();
        Assert.Contains("Bodega Carcelén", names);
        Assert.DoesNotContain("Bodega Central", names);

        var summary = await client.GetFromJsonAsync<JsonElement>("/api/v1/inventory/stock/summary", Ct);
        Assert.Equal(10, summary.GetProperty("productCount").GetInt32());
        Assert.True(summary.GetProperty("units").GetInt32() > 0);
        Assert.Equal(6, summary.GetProperty("flows").GetArrayLength());
    }

    [Fact]
    public async Task Scheduled_count_restricts_the_assignee_and_requires_independent_approval()
    {
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        // El conteo programado limita a la persona el resto del día: se asigna a quien no participa en otras pruebas.
        var (counter, auth) = await factory.LoginAsync("abajana@tecnosur.ec");
        var (_, locations) = await OptionsAsync(owner);
        var location = Id(locations, "name", "Bodega Central");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "America/Guayaquil").DateTime);
        var creation = await owner.PostAsJsonAsync("/api/v1/inventory/counts", new
        {
            locationId = location, counterUserId = auth.Session.User.Id, blind = true, scheduledFor = today,
        }, Ct);
        creation.EnsureSuccessStatusCode();
        var id = await creation.Content.ReadFromJsonAsync<Guid>(Ct);
        var path = $"/api/v1/inventory/counts/{id}";
        var session = await counter.GetFromJsonAsync<JsonElement>("/api/v1/auth/session", Ct);
        Assert.True(session.GetProperty("countOnly").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await counter.GetAsync("/api/v1/service/summary", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await counter.GetAsync($"/api/v1/inventory/counts/{Guid.NewGuid()}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsync(path + "/begin", null, Ct)).StatusCode);
        (await counter.PostAsync(path + "/begin", null, Ct)).EnsureSuccessStatusCode();
        var blind = await counter.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.All(blind.GetProperty("lines").EnumerateArray(), line => Assert.Equal(JsonValueKind.Null, line.GetProperty("expected").ValueKind));
        var visible = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
        var lines = visible.GetProperty("lines").EnumerateArray().Select(line => new
        {
            productId = line.GetProperty("productId").GetGuid(), counted = line.GetProperty("expected").GetDecimal(),
        }).ToArray();
        (await counter.PutAsJsonAsync(path + "/lines", new { lines }, Ct)).EnsureSuccessStatusCode();
        (await counter.PostAsync(path + "/submit", null, Ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await counter.PostAsync(path + "/approve", null, Ct)).StatusCode);
        (await owner.PostAsync(path + "/approve", null, Ct)).EnsureSuccessStatusCode();
        Assert.Equal("Approved", (await owner.GetFromJsonAsync<JsonElement>(path, Ct)).GetProperty("status").GetString());
    }
}
