using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Nexo.Api.IntegrationTests;

public sealed class PurchasingTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static async Task<(Guid Product, Guid Location)> ProductAndLocationAsync(HttpClient client, string code, string location)
    {
        var options = await client.GetFromJsonAsync<JsonElement>("/api/v1/inventory/options", Ct);
        return (options.GetProperty("products").EnumerateArray().First(p => p.GetProperty("code").GetString() == code).GetProperty("id").GetGuid(),
            options.GetProperty("locations").EnumerateArray().First(l => l.GetProperty("name").GetString() == location).GetProperty("id").GetGuid());
    }

    private static async Task<int> TotalAsync(HttpClient client, Guid product) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/v1/inventory/products/{product}", Ct)).GetProperty("total").GetInt32();

    [Fact]
    public async Task Purchase_order_is_received_in_parts_and_adds_stock_with_serials()
    {
        var (client, _) = await factory.LoginAsync("ploor@tecnosur.ec");
        var suppliers = await client.GetFromJsonAsync<JsonElement>("/api/v1/purchasing/suppliers", Ct);
        var supplier = suppliers.EnumerateArray().First(s => s.GetProperty("name").GetString() == "Grupo Cartimex").GetProperty("id").GetGuid();
        var (monitor, central) = await ProductAndLocationAsync(client, "SAM-S24C", "Bodega Central");
        var before = await TotalAsync(client, monitor);

        var created = await client.PostAsJsonAsync("/api/v1/purchasing/orders", new
        {
            supplierId = supplier, locationId = central, expectedOn = TestDates.InDays(20), send = false,
            lines = new[] { new { productId = monitor, quantity = 3, unitCost = 95m } },
        }, Ct);
        created.EnsureSuccessStatusCode();
        var orderId = await created.Content.ReadFromJsonAsync<Guid>(Ct);

        var draftReceive = await client.PostAsJsonAsync($"/api/v1/purchasing/orders/{orderId}/receptions", new
        {
            locationId = central, lines = new[] { new { productId = monitor, quantity = 1 } },
        }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, draftReceive.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/v1/purchasing/orders/{orderId}/send", null, Ct)).StatusCode);
        var partial = await client.PostAsJsonAsync($"/api/v1/purchasing/orders/{orderId}/receptions", new
        {
            locationId = central, document = "FAC-CARTIMEX-1", lines = new[] { new { productId = monitor, quantity = 2, serials = new[] { "MON-NEW-1", "MON-NEW-2" } } },
        }, Ct);
        partial.EnsureSuccessStatusCode();
        Assert.Equal(before + 2, await TotalAsync(client, monitor));

        var tooMany = await client.PostAsJsonAsync($"/api/v1/purchasing/orders/{orderId}/receptions", new
        {
            locationId = central, lines = new[] { new { productId = monitor, quantity = 5 } },
        }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);

        var orders = await client.GetFromJsonAsync<JsonElement>("/api/v1/purchasing/orders", Ct);
        var order = orders.EnumerateArray().First(o => o.GetProperty("id").GetGuid() == orderId);
        Assert.Equal("PartiallyReceived", order.GetProperty("status").GetString());
        Assert.Equal(1, order.GetProperty("lines")[0].GetProperty("pending").GetInt32());

        var receptions = await client.GetFromJsonAsync<JsonElement>("/api/v1/purchasing/receptions", Ct);
        Assert.Contains(receptions.EnumerateArray(), r => r.GetProperty("document").GetString() == "FAC-CARTIMEX-1");
    }

    [Fact]
    public async Task Customer_order_reserves_only_available_stock_and_tracks_payments()
    {
        var (client, _) = await factory.LoginAsync("kjaramillo@tecnosur.ec");
        var customers = await client.GetFromJsonAsync<JsonElement>("/api/v1/customers?search=Megaredes", Ct);
        var customer = customers[0].GetProperty("id").GetGuid();
        var (manager, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var (ups, _) = await ProductAndLocationAsync(manager, "FRZ-NT751", "Bodega Central");

        // El UPS tiene 1 unidad y ya está reservada para el pedido PC-0384: no queda nada por reservar.
        var created = await client.PostAsJsonAsync("/api/v1/customer-orders", new
        {
            customerId = customer, requiredOn = TestDates.InDays(25), reserve = true, initialPayment = 50m, paymentMethod = "Efectivo",
            lines = new[] { new { productId = ups, quantity = 2 } },
        }, Ct);
        created.EnsureSuccessStatusCode();
        var orderId = await created.Content.ReadFromJsonAsync<Guid>(Ct);
        var order = (await client.GetFromJsonAsync<JsonElement>("/api/v1/customer-orders", Ct)).EnumerateArray().First(o => o.GetProperty("id").GetGuid() == orderId);
        Assert.Equal(0, order.GetProperty("reservedUnits").GetInt32());
        Assert.Equal(144m, order.GetProperty("total").GetDecimal());
        Assert.Equal(94m, order.GetProperty("balance").GetDecimal());

        var tooMuch = await client.PostAsJsonAsync($"/api/v1/customer-orders/{orderId}/payments", new { amount = 500m, method = "Efectivo" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, tooMuch.StatusCode);
        var notReady = await client.PostAsJsonAsync($"/api/v1/customer-orders/{orderId}/ready", new { scheduledOn = (string?)null }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, notReady.StatusCode);
        var withPayments = await client.PostAsync($"/api/v1/customer-orders/{orderId}/cancel", null, Ct);
        Assert.Equal(HttpStatusCode.Conflict, withPayments.StatusCode);
    }

    [Fact]
    public async Task Late_orders_are_flagged_and_technician_cannot_see_purchasing()
    {
        var (client, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var orders = await client.GetFromJsonAsync<JsonElement>("/api/v1/customer-orders?openOnly=true", Ct);
        Assert.Equal("Late", orders.EnumerateArray().First(o => o.GetProperty("code").GetString() == "PC-0384").GetProperty("status").GetString());

        var (tech, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync("/api/v1/purchasing/orders", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync("/api/v1/customer-orders", Ct)).StatusCode);
    }
}
