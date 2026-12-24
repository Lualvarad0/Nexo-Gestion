using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Nexo.Api.IntegrationTests;

public sealed class SalesTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private sealed record Options(JsonElement Root)
    {
        public JsonElement Product(string code) => Root.GetProperty("products").EnumerateArray().First(p => p.GetProperty("code").GetString() == code);
        public Guid Location(string name) => Root.GetProperty("locations").EnumerateArray().First(l => l.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
        public Guid Customer(string idNumber) => Root.GetProperty("customers").EnumerateArray().First(c => c.GetProperty("idNumber").GetString() == idNumber).GetProperty("id").GetGuid();

        public int StockAt(string code, Guid location) =>
            Product(code).GetProperty("stockByLocation").TryGetProperty(location.ToString(), out var q) ? q.GetInt32() : 0;
    }

    private static async Task<Options> OptionsAsync(HttpClient client) => new(await client.GetFromJsonAsync<JsonElement>("/api/v1/sales/options", Ct));

    private static async Task<JsonElement> SaleAsync(HttpClient client, Guid id) => await client.GetFromJsonAsync<JsonElement>($"/api/v1/sales/{id}", Ct);

    [Fact]
    public async Task Card_sale_uses_card_price_removes_stock_and_logs_the_invoice()
    {
        var (client, _) = await factory.LoginAsync("kjaramillo@tecnosur.ec");
        var options = await OptionsAsync(client);
        var store = options.Location("Tienda Centro");
        var cardPrice = options.Product("TPL-SG108").GetProperty("cardPrice").GetDecimal();
        Assert.True(cardPrice > options.Product("TPL-SG108").GetProperty("cashPrice").GetDecimal());
        var before = options.StockAt("TPL-SG108", store);

        var response = await client.PostAsJsonAsync("/api/v1/sales", new
        {
            customerId = options.Customer("0923456781"), locationId = store, paymentMethod = "Tarjeta",
            lines = new[] { new { productId = options.Product("TPL-SG108").GetProperty("id").GetGuid(), quantity = 2 } },
        }, Ct);
        response.EnsureSuccessStatusCode();
        var created = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(cardPrice * 2, created.GetProperty("total").GetDecimal());
        Assert.Equal(0m, created.GetProperty("balance").GetDecimal());
        Assert.StartsWith("001-002-", created.GetProperty("invoice").GetString());

        Assert.Equal(before - 2, (await OptionsAsync(client)).StockAt("TPL-SG108", store));
        var (manager, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var movements = await manager.GetFromJsonAsync<JsonElement>("/api/v1/inventory/movements?type=Sale", Ct);
        Assert.Contains(movements.EnumerateArray(), m => m.GetProperty("reference").GetString() == $"Factura {created.GetProperty("invoice").GetString()}");
    }

    [Fact]
    public async Task Credit_sale_keeps_a_balance_until_it_is_paid()
    {
        var (client, _) = await factory.LoginAsync("kjaramillo@tecnosur.ec");
        var options = await OptionsAsync(client);
        var response = await client.PostAsJsonAsync("/api/v1/sales", new
        {
            customerId = options.Customer("0991998877001"), locationId = options.Location("Tienda Centro"), paymentMethod = "Crédito 30 días",
            lines = new[] { new { productId = options.Product("LOG-M170").GetProperty("id").GetGuid(), quantity = 3 } },
        }, Ct);
        response.EnsureSuccessStatusCode();
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        var sale = await SaleAsync(client, id);
        var total = sale.GetProperty("total").GetDecimal();
        Assert.Equal(total, sale.GetProperty("balance").GetDecimal());
        Assert.Equal("Pending", sale.GetProperty("paymentStatus").GetString());

        var tooMuch = await client.PostAsJsonAsync($"/api/v1/sales/{id}/payments", new { amount = total + 1, method = "Efectivo" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, tooMuch.StatusCode);
        (await client.PostAsJsonAsync($"/api/v1/sales/{id}/payments", new { amount = 10m, method = "Efectivo" }, Ct)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/v1/sales/{id}/payments", new { amount = total - 10m, method = "Transferencia" }, Ct)).EnsureSuccessStatusCode();

        sale = await SaleAsync(client, id);
        Assert.Equal("Paid", sale.GetProperty("paymentStatus").GetString());
        Assert.Equal(["Abono", "Pago completo"], sale.GetProperty("payments").EnumerateArray().Select(p => p.GetProperty("kind").GetString()));

        var collections = await client.GetFromJsonAsync<JsonElement>("/api/v1/sales/collections", Ct);
        Assert.Contains(collections.GetProperty("debts").EnumerateArray(), d => d.GetProperty("invoice").GetString() == "001-002-000004401" &&
                                                                               d.GetProperty("paymentStatus").GetString() == "Overdue");
    }

    [Fact]
    public async Task Reserved_units_cannot_be_sold_but_invoicing_the_order_closes_it_and_carries_its_payments()
    {
        var (client, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var options = await OptionsAsync(client);

        // El UPS de la Tienda Centro está reservado para el pedido PC-0384.
        var reserved = await client.PostAsJsonAsync("/api/v1/sales", new
        {
            customerId = options.Customer("0923456781"), locationId = options.Location("Tienda Centro"), paymentMethod = "Contado",
            lines = new[] { new { productId = options.Product("FRZ-NT751").GetProperty("id").GetGuid(), quantity = 1 } },
        }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, reserved.StatusCode);

        var customer = options.Customer("0991998877001");
        var switchId = options.Product("TPL-SG108").GetProperty("id").GetGuid();
        var order = await client.PostAsJsonAsync("/api/v1/customer-orders", new
        {
            customerId = customer, requiredOn = TestDates.InDays(25), reserve = true, initialPayment = 20m, paymentMethod = "Efectivo",
            lines = new[] { new { productId = switchId, quantity = 2, unitPrice = 30m } },
        }, Ct);
        order.EnsureSuccessStatusCode();
        var orderId = await order.Content.ReadFromJsonAsync<Guid>(Ct);

        var sold = await client.PostAsJsonAsync("/api/v1/sales", new
        {
            customerId = customer, locationId = options.Location("Bodega Central"), paymentMethod = "Contado", customerOrderId = orderId,
            lines = Array.Empty<object>(), amountPaid = 0m,
        }, Ct);
        sold.EnsureSuccessStatusCode();
        var sale = await SaleAsync(client, (await sold.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid());
        Assert.Equal(60m, sale.GetProperty("total").GetDecimal());
        Assert.Equal(20m, sale.GetProperty("paid").GetDecimal());
        Assert.StartsWith("PC-", sale.GetProperty("customerOrder").GetString());

        var orders = await client.GetFromJsonAsync<JsonElement>("/api/v1/customer-orders", Ct);
        Assert.Equal("Delivered", orders.EnumerateArray().First(o => o.GetProperty("id").GetGuid() == orderId).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Pending_pickup_gets_reminders_and_closes_when_delivered()
    {
        var (client, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var options = await OptionsAsync(client);
        var created = await client.PostAsJsonAsync("/api/v1/sales", new
        {
            customerId = options.Customer("0992765432001"), locationId = options.Location("Bodega Central"), paymentMethod = "Transferencia",
            lines = new[] { new { productId = options.Product("TPL-C6").GetProperty("id").GetGuid(), quantity = 1 } },
            pendingPickup = true, pickupOn = TestDates.InDays(10),
        }, Ct);
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        var pickups = await client.GetFromJsonAsync<JsonElement>("/api/v1/sales/pickups", Ct);
        Assert.Contains(pickups.GetProperty("pending").EnumerateArray(), p => p.GetProperty("saleId").GetGuid() == id);

        var none = await client.PostAsJsonAsync($"/api/v1/sales/{id}/reminders", new { notifyCustomer = false, notifyStaff = false }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, none.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync($"/api/v1/sales/{id}/reminders", new { notifyCustomer = false, notifyStaff = true }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync($"/api/v1/sales/{id}/response", new { channel = "Llamada", response = "Pasa su hijo", pickupOn = TestDates.InDays(11) }, Ct)).StatusCode);

        var missing = await client.PostAsJsonAsync($"/api/v1/sales/{id}/delivery", new { receivedBy = "", receivedById = "" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync($"/api/v1/sales/{id}/delivery", new { receivedBy = "Luis Pérez", receivedById = "0912345678" }, Ct)).StatusCode);

        pickups = await client.GetFromJsonAsync<JsonElement>("/api/v1/sales/pickups", Ct);
        Assert.DoesNotContain(pickups.GetProperty("pending").EnumerateArray(), p => p.GetProperty("saleId").GetGuid() == id);
        Assert.Contains(pickups.GetProperty("delivered").EnumerateArray(), p => p.GetProperty("receivedBy").GetString() == "Luis Pérez");
    }

    [Fact]
    public async Task Technician_cannot_see_sales()
    {
        var (tech, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync("/api/v1/sales", Ct)).StatusCode);
    }
}
