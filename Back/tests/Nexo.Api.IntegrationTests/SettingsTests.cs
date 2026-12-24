using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Nexo.Api.IntegrationTests;

public sealed class SettingsTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public void Tax_policy_separates_included_tax_and_rounds_at_invoice_level()
    {
        Assert.Equal((100m, 15m, 115m), new Nexo.Domain.Platform.Pricing().Calculate(100m));
        Assert.Equal((100m, 15m, 115m), new Nexo.Domain.Platform.Pricing(15, true).Calculate(115m));
        Assert.Equal(12m, new Nexo.Domain.Platform.Pricing(15, false, "Unidad").Calculate(10m).Total);
    }

    // PNG de 1×1 píxel.
    private const string Png = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";

    [Fact]
    public async Task Configuration_validates_concurrency_logo_and_workshop()
    {
        const string url = "/api/v1/settings/configuration";
        var ct = TestContext.Current.CancellationToken;
        var (tech, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync(url, ct)).StatusCode);
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var payload = await owner.GetFromJsonAsync<System.Text.Json.Nodes.JsonObject>(url, ct);
        var version = payload!["rowVersion"]!.GetValue<uint>();
        var invalid = await owner.PostAsJsonAsync(url + "/logo", new { rowVersion = version, logo = "not an image" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        payload["sales"]!["rate"] = -1;
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync(url, payload, ct)).StatusCode);
        payload.Remove("sales");
        var workshop = payload["workshop"]!;
        var red = workshop["red"]!.GetValue<int>();
        workshop["red"] = workshop["amber"]!.GetValue<int>();
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync(url, payload, ct)).StatusCode);
        workshop["red"] = red;
        var next = workshop["rules"]!["next"]!.GetValue<int>();
        workshop["rules"]!["next"] = workshop["last"]!.GetValue<int>();
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync(url, payload, ct)).StatusCode);
        workshop["rules"]!["next"] = next;
        (await owner.PutAsJsonAsync(url, payload, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PutAsJsonAsync(url, payload, ct)).StatusCode);
    }

    [Fact]
    public async Task Owner_updates_identity_logo_and_service_ticket()
    {
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var settings = await owner.GetFromJsonAsync<JsonElement>("/api/v1/settings", Ct);
        Assert.Equal("TecnoSur", settings.GetProperty("name").GetString());

        var badLogo = await owner.PutAsJsonAsync("/api/v1/settings/logo", new { dataUrl = "data:image/png;base64,PHN2Zz48L3N2Zz4=" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, badLogo.StatusCode);
        var logo = await owner.PutAsJsonAsync("/api/v1/settings/logo", new { dataUrl = Png }, Ct);
        logo.EnsureSuccessStatusCode();
        Assert.StartsWith("data:image/png;base64,", (await logo.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("logoDataUrl").GetString());

        var ticket = await owner.PutAsJsonAsync("/api/v1/settings/service-ticket", new
        {
            title = "Comprobante de recepción", importantNotes = "Respalde su información.", footer = "Gracias por su confianza",
            showLogo = true, showSignatures = true, showPrices = true, copies = 2,
        }, Ct);
        ticket.EnsureSuccessStatusCode();

        // Cualquier colaborador puede leer los datos para imprimir.
        var (tech, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var print = await tech.GetFromJsonAsync<JsonElement>("/api/v1/settings/print-profile", Ct);
        Assert.Equal("Comprobante de recepción", print.GetProperty("serviceTicket").GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync("/api/v1/settings", Ct)).StatusCode);
    }

    [Fact]
    public async Task Technical_settings_require_company_admin_and_snapshot_review_fee()
    {
        var (tech, auth) = await factory.LoginAsync("mvelez@tecnosur.ec");
        // Carla pertenece a dos empresas: se fija TecnoSur, la misma de Marco, para no depender de su última empresa usada.
        var (manager, _) = await factory.LoginAsync("carla.mendoza@tecnosur.ec", auth.Session.Workspace!.Id);
        var (readOnly, _) = await factory.LoginAsync("sfranco@tecnosur.ec");
        var (admin, _) = await factory.LoginAsync("respinoza@tecnosur.ec");
        var ticket = new { title = "Ingreso al taller", importantNotes = "", showLogo = true, showSignatures = true, showPrices = true, copies = 1 };
        var technical = new { generalReviewFee = 15m, deviceFees = new[] { new { deviceType = "Laptop", amount = 20m } }, ticketLogo = Png };
        var settings = new { ticket, technical };

        Assert.Equal(HttpStatusCode.Forbidden, (await readOnly.PutAsJsonAsync("/api/v1/settings/technical", settings, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync("/api/v1/configuracion/servicio", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync("/api/v1/configuracion/servicio", settings, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.PutAsJsonAsync("/api/v1/settings/technical", settings, Ct)).StatusCode);
        (await tech.GetAsync("/api/v1/configuracion/servicio/publica", Ct)).EnsureSuccessStatusCode();
        (await admin.GetAsync("/api/v1/configuracion/servicio", Ct)).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync("/api/v1/configuracion/servicio", settings, Ct)).EnsureSuccessStatusCode();
        var print = await manager.GetFromJsonAsync<JsonElement>("/api/v1/settings/print-profile", Ct);
        Assert.Equal(Png, print.GetProperty("technical").GetProperty("ticketLogo").GetString());
        Assert.Equal(1, print.GetProperty("serviceTicket").GetProperty("copies").GetInt32());

        var options = await tech.GetFromJsonAsync<JsonElement>("/api/v1/service/form-options", Ct);
        var customerId = options.GetProperty("customers").EnumerateArray().First().GetProperty("id").GetGuid();
        var received = await tech.PostAsJsonAsync("/api/v1/service/orders", new
        {
            customerId, deviceType = "Laptop", brand = "Marca", model = "Modelo", serialNumber = "REVIEW-TEST",
            reportedIssue = "Prueba de tarifa", technicianId = auth.Session.User.Id,
        }, Ct);
        received.EnsureSuccessStatusCode();
        var id = (await received.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        (await admin.PutAsJsonAsync("/api/v1/settings/technical", settings with
        {
            technical = technical with { deviceFees = new[] { new { deviceType = "Laptop", amount = 35m } } },
        }, Ct)).EnsureSuccessStatusCode();
        var order = await tech.GetFromJsonAsync<JsonElement>($"/api/v1/service/orders/{id}", Ct);
        Assert.Equal(20m, order.GetProperty("reviewFee").GetDecimal());
    }

    [Fact]
    public async Task Technical_settings_store_pickup_template_and_payment_methods()
    {
        var (tech, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var (readOnly, _) = await factory.LoginAsync("sfranco@tecnosur.ec");
        var (admin, _) = await factory.LoginAsync("respinoza@tecnosur.ec");
        var template = new { subject = "Retiro de {orden}", body = "Hola {cliente}, tu {equipo} está listo." };
        Assert.Equal(HttpStatusCode.Forbidden, (await readOnly.PutAsJsonAsync("/api/v1/settings/pickup-reminder", template, Ct)).StatusCode);
        (await admin.PutAsJsonAsync("/api/v1/settings/pickup-reminder", template, Ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/v1/settings/service-payments", new { methods = Array.Empty<string>() }, Ct)).StatusCode);
        (await admin.PutAsJsonAsync("/api/v1/settings/service-payments", new { methods = new[] { "Transferencia", "Tarjeta" } }, Ct)).EnsureSuccessStatusCode();
        var profile = await tech.GetFromJsonAsync<JsonElement>("/api/v1/settings/print-profile", Ct);
        var settings = profile.GetProperty("technical");
        Assert.Equal(template.subject, settings.GetProperty("reminder").GetProperty("subject").GetString());
        Assert.Equal(2, settings.GetProperty("paymentMethods").GetArrayLength());
        var orders = await tech.GetFromJsonAsync<JsonElement>("/api/v1/service/orders?status=Received", Ct);
        var id = orders.EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await tech.PostAsync($"/api/v1/service/orders/{id}/pickup-reminder", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Imports_customers_and_products_from_csv()
    {
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var suffix = Random.Shared.Next(10_000_000, 99_999_999).ToString();
        var customers = await owner.PostAsJsonAsync("/api/v1/settings/import/customers", new
        {
            csv = $"Nombre;Identificación;Tipo;Ciudad;Correo\nTaller Importado;3012345678;Natural;Guayaquil;taller@ejemplo.test\nSin cédula;123;Natural;Quito;\n",
        }, Ct);
        customers.EnsureSuccessStatusCode();
        var result = await customers.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(1, result.GetProperty("created").GetInt32());
        Assert.Equal(3, result.GetProperty("errors")[0].GetProperty("row").GetInt32());

        var products = await owner.PostAsJsonAsync("/api/v1/settings/import/products", new
        {
            csv = $"codigo,nombre,categoria,costo,precio,serie\nIMP-{suffix},Cable importado,Accesorios,\"1,50\",3.99,no\n",
        }, Ct);
        products.EnsureSuccessStatusCode();
        Assert.Equal(1, (await products.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("created").GetInt32());
    }

    [Fact]
    public async Task Disabled_modules_disappear_from_permissions_and_the_api()
    {
        var (owner, _) = await factory.LoginAsync("jparedes@climatec.ec");
        var all = new[] { "Home", "Calendar", "Inventory", "Tools", "Purchases", "CustomerOrders", "Customers", "Service", "Visits", "Reports", "Team", "Settings" };
        var invalid = await owner.PutAsJsonAsync("/api/v1/settings/modules", new { enabled = new[] { "Service", "Sales" } }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        (await owner.PutAsJsonAsync("/api/v1/settings/modules", new { enabled = all }, Ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/v1/sales", Ct)).StatusCode);
        var (fresh, _) = await factory.LoginAsync("jparedes@climatec.ec");
        var session = await fresh.GetFromJsonAsync<JsonElement>("/api/v1/auth/session", Ct);
        Assert.DoesNotContain(session.GetProperty("permissions").EnumerateArray(), p => p.GetString()!.StartsWith("Sales."));

        (await owner.PutAsJsonAsync("/api/v1/settings/modules", new { enabled = all.Append("Sales") }, Ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/v1/sales", Ct)).StatusCode);
    }

    [Fact]
    public async Task Calendar_shows_birthdays_and_the_company_anniversary()
    {
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var items = await owner.GetFromJsonAsync<JsonElement>("/api/v1/calendar?from=2026-12-01&to=2026-12-31", Ct);
        Assert.Contains(items.EnumerateArray(), i => i.GetProperty("kind").GetString() == "Birthday" && i.GetProperty("title").GetString() == "Cumpleaños de Kevin Jaramillo");
        Assert.Contains(items.EnumerateArray(), i => i.GetProperty("kind").GetString() == "CompanyAnniversary" && i.GetProperty("title").GetString()!.Contains("12 años"));
    }
}
