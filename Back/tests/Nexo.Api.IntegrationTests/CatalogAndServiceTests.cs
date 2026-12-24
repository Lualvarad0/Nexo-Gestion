using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Nexo.Api.IntegrationTests;

public sealed class CatalogAndServiceTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static object Product(string code, decimal cash, decimal? card = null) => new
    {
        code, name = $"Producto {code}", category = "Accesorios", supplier = "Tecnomega", cost = 5m, cashPrice = cash,
        cardPrice = card, tracksSerial = false, minStock = 2,
    };

    [Fact]
    public async Task Catalog_crud_with_card_price_rule_and_soft_delete()
    {
        var (client, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");

        var created = await client.PostAsJsonAsync("/api/v1/catalog/products", Product("crud-01", 100m), Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var product = (await created.Content.ReadFromJsonAsync<ProductInfo>(NexoApiFactory.Json, Ct))!;
        Assert.Equal("CRUD-01", product.Code);
        Assert.Equal(106m, product.CardPrice);
        Assert.False(product.CardPriceIsManual);

        var duplicate = await client.PostAsJsonAsync("/api/v1/catalog/products", Product("CRUD-01", 50m), Ct);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var updated = await client.PutAsJsonAsync($"/api/v1/catalog/products/{product.Id}", Product("CRUD-01", 100m, 110m), Ct);
        updated.EnsureSuccessStatusCode();
        var manual = (await updated.Content.ReadFromJsonAsync<ProductInfo>(NexoApiFactory.Json, Ct))!;
        Assert.Equal(110m, manual.CardPrice);
        Assert.True(manual.CardPriceIsManual);

        var sorted = await client.GetFromJsonAsync<ProductList>("/api/v1/catalog/products?sort=cashPrice&desc=true&pageSize=3", NexoApiFactory.Json, Ct);
        Assert.Equal(849m, sorted!.Page.Items[0].CashPrice);
        Assert.Equal(3, sorted.Page.Items.Count);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/catalog/products/{product.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/catalog/products/{product.Id}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Invalid_product_returns_spanish_validation_errors()
    {
        var (client, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var response = await client.PostAsJsonAsync("/api/v1/catalog/products", Product("", 0m), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var errors = body.GetProperty("errors");
        Assert.Equal("El código es obligatorio.", errors.GetProperty("code")[0].GetString());
        Assert.Equal("El precio de contado debe ser mayor que cero.", errors.GetProperty("cashPrice")[0].GetString());
    }

    [Fact]
    public async Task Delivery_requires_cashier_and_company_requirements()
    {
        var (client, auth) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var summary = await client.GetFromJsonAsync<JsonElement>("/api/v1/service/summary", Ct);
        Assert.True(summary.GetProperty("myOpen").GetInt32() >= 3);

        var orders = await client.GetFromJsonAsync<JsonElement>("/api/v1/service/orders?search=ST-1030", Ct);
        var orderId = orders[0].GetProperty("id").GetGuid();

        var before = await client.GetFromJsonAsync<JsonElement>($"/api/v1/service/orders/{orderId}", Ct);
        var deliver = new { method = before.GetProperty("paymentMethods")[0].GetString(),
            amount = before.GetProperty("totals").GetProperty("balance").GetDecimal(),
            signature = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a6QAAAABJRU5ErkJggg==",
            checkedKeys = new[] { "final-check" }, receiverName = "Wilson Pincay", receiverIdNumber = "0912345670",
            payment = "PaidAtCashier", note = (string?)null };
        var denied = await client.PostAsJsonAsync($"/api/v1/service/orders/{orderId}/deliver", deliver, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var technician = client;
        (client, auth) = await factory.LoginAsync("kjaramillo@tecnosur.ec");
        var missing = await client.PostAsJsonAsync($"/api/v1/service/orders/{orderId}/deliver", deliver, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        var problem = await missing.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.StartsWith("Falta: Accesorios verificados", problem.GetProperty("detail").GetString());

        var complete = deliver with { checkedKeys = ["final-check", "accessories-verified", "payment-confirmed", "customer-consent"] };
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync($"/api/v1/service/orders/{orderId}/deliver", complete, Ct)).StatusCode);

        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/v1/service/orders/{orderId}", Ct);
        Assert.Equal("Delivered", detail.GetProperty("status").GetString());
        Assert.Equal(auth.Session.User.FullName, detail.GetProperty("deliveredBy").GetProperty("name").GetString());

        var note = await technician.PostAsJsonAsync($"/api/v1/service/orders/{orderId}/notes", new { text = "Después de entregar" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, note.StatusCode);
    }

    [Fact]
    public async Task Reception_creates_order_and_status_flow_is_enforced()
    {
        var (client, auth) = await factory.LoginAsync("abajana@tecnosur.ec");
        var options = await client.GetFromJsonAsync<JsonElement>("/api/v1/service/form-options", Ct);
        var customerId = options.GetProperty("customers")[0].GetProperty("id").GetGuid();

        var created = await client.PostAsJsonAsync("/api/v1/service/orders", new
        {
            customerId, deviceType = "Laptop", brand = "Asus", model = "VivoBook 15", serialNumber = "R9N0CV12A88",
            accessories = "Cargador", condition = "Esquina golpeada", reportedIssue = "Se reinicia", technicianId = auth.Session.User.Id,
        }, Ct);
        created.EnsureSuccessStatusCode();
        var order = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var id = order.GetProperty("id").GetGuid();
        Assert.StartsWith("ST-", order.GetProperty("code").GetString());

        var skip = await client.PostAsJsonAsync($"/api/v1/service/orders/{id}/advance", new { status = "Repairing" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, skip.StatusCode);
        (await client.PostAsJsonAsync($"/api/v1/service/orders/{id}/advance", new { status = "Diagnosing" }, Ct)).EnsureSuccessStatusCode();
        var noDiagnosis = await client.PostAsJsonAsync($"/api/v1/service/orders/{id}/advance", new { status = "PendingApproval" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, noDiagnosis.StatusCode);
    }
}
