using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nexo.Application.Inventory;
using Nexo.Application.Service;
using Nexo.Domain.Catalog;
using Nexo.Domain.Inventory;
using Nexo.Domain.Service;

namespace Nexo.Api.IntegrationTests;

/// <summary>Rediseño de Inventario: reservas, materiales usados, kits, herramientas y permisos (contra PostgreSQL real).</summary>
public sealed class InventarioTests(NexoApiFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<T> Ok<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private static async Task<ArticuloFila> ArticleAsync(HttpClient client, string code)
    {
        var page = (await client.GetFromJsonAsync<ArticulosPagina>($"/api/inventario/articulos?tipo=todos&q={code}", Json, Ct))!;
        return page.Items.Single(i => i.Codigo == code);
    }

    /// <summary>Crea una orden recibida en taller (técnico = quien llama).</summary>
    private static async Task<Guid> NewOrderAsync(HttpClient client, Guid technician, string issue)
    {
        const string root = "/api/servicio";
        var catalog = (await client.GetFromJsonAsync<IntakeCatalog>(root + "/tipos-equipo", Json, Ct))!;
        var customers = (await client.GetFromJsonAsync<IntakeCustomer[]>(root + "/recepcion/clientes", Json, Ct))!;
        var intake = new IntakeUpload(Guid.NewGuid(), customers[0].Id, catalog.Tipos[0].Id, technician, "Lenovo", "IdeaPad 3",
            "INV-" + Guid.NewGuid().ToString("N")[..10], PowerAtIntake.NoProbado, [], [], null, issue, IntakePriority.Normal,
            DateOnly.Parse(catalog.Hoy), 40m, 0, null, false, null, null, []);
        using var multipart = new MultipartFormDataContent();
        multipart.Add(JsonContent.Create(intake, options: Json), "datos");
        using var response = await client.PostAsync(root + "/ordenes/recepcion", multipart, Ct);
        return (await Ok<IntakeCreated>(response)).Id;
    }

    [Fact]
    public async Task Approving_a_quote_reserves_the_part_and_confirming_materials_takes_it_from_stock()
    {
        var (tech, auth) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var (admin, _) = await factory.LoginAsync("respinoza@tecnosur.ec");
        var orderId = await NewOrderAsync(tech, auth.Session.User.Id, "Disco lento, cambiar por SSD");
        var ssd = await ArticleAsync(admin, "KNG-A400-480");
        var materials = $"/api/servicio/ordenes/{orderId}/materiales";

        var draft = await Ok<MaterialesDto>(await tech.PutAsJsonAsync(materials,
            new GuardarMateriales(null, [new MaterialEntrada(ssd.Id, 1, null, false)]), Json, Ct));
        Assert.Equal(39m, draft.Resumen.MaterialesCobrados);
        Assert.Null(draft.Resumen.Margen); // el técnico no ve costos ni margen

        // Presupuesto enviado y aprobado desde el tablero: el SSD queda reservado.
        var item = $"/api/servicio/ordenes/{orderId}";
        var board = (await tech.GetFromJsonAsync<BoardPage>("/api/servicio/ordenes?q=cambiar por SSD", Json, Ct))!.Items.First(i => i.Id == orderId);
        var diag = await Ok<BoardMoved>(await tech.PostAsJsonAsync(item + "/estado", new BoardMove(ServiceOrderStatus.Diagnosing, board.RowVersion, null, null, null), Json, Ct));
        var quote = await Ok<BoardMoved>(await tech.PostAsJsonAsync(item + "/estado",
            new BoardMove(ServiceOrderStatus.PendingApproval, diag.Orden.RowVersion, new BoardQuote(64, "SSD + mano de obra"), null, null), Json, Ct));
        await Ok<BoardItem>(await tech.PostAsJsonAsync(item + "/presupuesto/respuesta", new BoardQuoteDecision(true, quote.Orden.RowVersion), Json, Ct));
        var reserved = await ArticleAsync(admin, "KNG-A400-480");
        Assert.Equal(ssd.Reservado + 1, reserved.Reservado);
        Assert.Equal(ssd.Disponible - 1, reserved.Disponible);

        var confirmed = await Ok<MaterialesDto>(await tech.PostAsync(materials + "/confirmar", null, Ct));
        Assert.True(confirmed.Confirmado);
        var after = await ArticleAsync(admin, "KNG-A400-480");
        Assert.Equal(ssd.Stock - 1, after.Stock);
        Assert.Equal(ssd.Reservado, after.Reservado);
        var moves = (await admin.GetFromJsonAsync<MovimientoFila[]>($"/api/inventario/movimientos?ordenId={orderId}", Json, Ct))!;
        Assert.Contains(moves, m => m.Tipo == MovementType.ServiceUse && m.Cantidad == -1);
        Assert.Contains(moves, m => m.Tipo == MovementType.Reserve);

        // Ya confirmado: no se puede volver a editar.
        using var again = await tech.PutAsJsonAsync(materials, new GuardarMateriales(null, []), Json, Ct);
        var admView = await Ok<MaterialesDto>(await admin.GetAsync(materials, Ct));
        Assert.Equal(24m, admView.Resumen.CostoMateriales);
        Assert.Equal(admView.Resumen.TotalCliente - 24m, admView.Resumen.Margen);
    }

    [Fact]
    public async Task Maintenance_recipe_is_suggested_adjusted_and_consumed_from_the_workshop()
    {
        var (tech, auth) = await factory.LoginAsync("abajana@tecnosur.ec");
        var (admin, _) = await factory.LoginAsync("respinoza@tecnosur.ec");
        var orderId = await NewOrderAsync(tech, auth.Session.User.Id, "Mantenimiento preventivo");
        var materials = $"/api/servicio/ordenes/{orderId}/materiales";
        var paste = await ArticleAsync(admin, "MX4");

        var withType = await Ok<MaterialesDto>(await tech.PutAsJsonAsync(materials,
            new GuardarMateriales("Mantenimiento preventivo de laptop", []), Json, Ct));
        Assert.Equal("Mantenimiento preventivo de laptop", withType.Receta);
        Assert.Equal(3, withType.Lineas.Count);
        Assert.All(withType.Lineas, l => Assert.True(l.Sugerido));

        var adjusted = withType.Lineas.Select(l => new MaterialEntrada(l.ArticuloId, l.ArticuloId == paste.Id ? 0.3m : l.Cantidad, l.UbicacionId, true)).ToList();
        await Ok<MaterialesDto>(await tech.PutAsJsonAsync(materials, new GuardarMateriales(null, adjusted), Json, Ct));
        await Ok<MaterialesDto>(await tech.PostAsync(materials + "/confirmar", null, Ct));
        var after = await ArticleAsync(admin, "MX4");
        Assert.Equal(paste.Stock - 0.3m, after.Stock);
        var moves = (await admin.GetFromJsonAsync<MovimientoFila[]>($"/api/inventario/movimientos?ordenId={orderId}", Json, Ct))!;
        Assert.Equal(3, moves.Count(m => m.Tipo == MovementType.SupplyUse));
    }

    [Fact]
    public async Task Two_technicians_cannot_both_use_the_last_unit()
    {
        var (admin, _) = await factory.LoginAsync("respinoza@tecnosur.ec");
        var code = "ULT-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var created = await Ok<ArticuloFila>(await admin.PostAsJsonAsync("/api/inventario/articulos",
            new GuardarArticulo(code, "Repuesto único", "Pruebas", ItemKind.SparePart, UnitOfMeasure.Unit, false, false, 1, 10, 20, false, null, null), Json, Ct));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync("/api/inventario/entradas",
            new RegistrarEntrada("Proveedor", "F-1", null, null, [new LineaEntrada(created.Id, 1, 10, null)]), Json, Ct)).StatusCode);

        var (marco, marcoAuth) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var (andrea, andreaAuth) = await factory.LoginAsync("abajana@tecnosur.ec");
        var first = await NewOrderAsync(marco, marcoAuth.Session.User.Id, "Última unidad A");
        var second = await NewOrderAsync(andrea, andreaAuth.Session.User.Id, "Última unidad B");
        foreach (var (client, order) in new[] { (marco, first), (andrea, second) })
            await Ok<MaterialesDto>(await client.PutAsJsonAsync($"/api/servicio/ordenes/{order}/materiales",
                new GuardarMateriales(null, [new MaterialEntrada(created.Id, 1, null, false)]), Json, Ct));

        var results = await Task.WhenAll(
            marco.PostAsync($"/api/servicio/ordenes/{first}/materiales/confirmar", null, Ct),
            andrea.PostAsync($"/api/servicio/ordenes/{second}/materiales/confirmar", null, Ct));
        Assert.Equal(1, results.Count(r => r.IsSuccessStatusCode));
        Assert.Contains(results, r => r.StatusCode == HttpStatusCode.Conflict);
        var after = await ArticleAsync(admin, code);
        Assert.Equal(0m, after.Stock);
    }

    [Fact]
    public async Task Technician_cannot_adjust_or_see_stock_value_but_uses_kit_and_tools()
    {
        var (tech, auth) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var summary = (await tech.GetFromJsonAsync<InventarioResumen>("/api/inventario/resumen", Json, Ct))!;
        Assert.Null(summary.ValorStock);
        Assert.False(summary.Permisos.Gestionar);
        Assert.NotNull(summary.Permisos.MiKitId);
        var page = (await tech.GetFromJsonAsync<ArticulosPagina>("/api/inventario/articulos", Json, Ct))!;
        Assert.All(page.Items, i => Assert.Null(i.Costo));

        var mx4 = page.Items.First(i => i.Codigo == "MX4");
        var central = mx4.Ubicaciones.First().UbicacionId;
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.PostAsJsonAsync("/api/inventario/ajustes",
            new RegistrarAjuste(central, [new LineaAjuste(mx4.Id, 10)], "Conteo"), Json, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.PostAsJsonAsync("/api/inventario/entradas",
            new RegistrarEntrada(null, null, null, null, [new LineaEntrada(mx4.Id, 1, 1, null)]), Json, Ct)).StatusCode);

        var kit = (await tech.GetFromJsonAsync<KitDto>("/api/inventario/kits/mio", Json, Ct))!;
        Assert.True(kit.PorReponer > 0);
        var requested = await Ok<KitDto>(await tech.PostAsJsonAsync($"/api/inventario/kits/{kit.UbicacionId}/solicitar-reposicion",
            new SolicitarReposicion("Para la semana"), Json, Ct));
        Assert.True(requested.SolicitudPendiente);

        // Herramientas: se presta a su nombre y la devuelve; no puede darla de baja.
        var tools = (await tech.GetFromJsonAsync<HerramientasVista>("/api/inventario/herramientas?estado=disponibles", Json, Ct))!;
        var tool = tools.Items.First();
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.PostAsJsonAsync($"/api/inventario/herramientas/{tool.Id}/prestar",
            new PrestarHerramienta(tools.Personas.First(p => p.Id != auth.Session.User.Id).Id, Nexo.Domain.Tools.LoanDestination.Store, null), Json, Ct)).StatusCode);
        var lent = await Ok<HerramientaFila>(await tech.PostAsJsonAsync($"/api/inventario/herramientas/{tool.Id}/prestar",
            new PrestarHerramienta(auth.Session.User.Id, Nexo.Domain.Tools.LoanDestination.Visit, DateOnly.FromDateTime(DateTime.Today).AddDays(2)), Json, Ct));
        Assert.Equal(Nexo.Domain.Tools.ToolStatus.InField, lent.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.PostAsJsonAsync($"/api/inventario/herramientas/{tool.Id}/dar-de-baja",
            new BajaHerramienta("Rota"), Json, Ct)).StatusCode);
        var back = await Ok<HerramientaFila>(await tech.PostAsJsonAsync($"/api/inventario/herramientas/{tool.Id}/devolver",
            new DevolverHerramienta("Bueno", null), Json, Ct));
        Assert.Equal(Nexo.Domain.Tools.ToolStatus.Available, back.Estado);
        var history = (await tech.GetFromJsonAsync<HerramientaHistorial>($"/api/inventario/herramientas/{tool.Id}/historial", Json, Ct))!;
        Assert.NotEmpty(history.Prestamos);
    }

    [Fact]
    public async Task Purchase_entries_recalculate_average_cost_and_adjustments_need_a_reason()
    {
        var (admin, _) = await factory.LoginAsync("respinoza@tecnosur.ec");
        var code = "PROM-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var item = await Ok<ArticuloFila>(await admin.PostAsJsonAsync("/api/inventario/articulos",
            new GuardarArticulo(code, "Cable de prueba", "Redes", ItemKind.Supply, UnitOfMeasure.Meter, true, true, 10, 0, 1, false, null, null), Json, Ct));
        await admin.PostAsJsonAsync("/api/inventario/entradas", new RegistrarEntrada("P", "F-9", null, null, [new LineaEntrada(item.Id, 100, 0.30m, null)]), Json, Ct);
        await admin.PostAsJsonAsync("/api/inventario/entradas", new RegistrarEntrada("P", "F-10", null, null, [new LineaEntrada(item.Id, 50, 0.45m, null)]), Json, Ct);
        var after = await ArticleAsync(admin, code);
        Assert.Equal(150m, after.Stock);
        Assert.Equal(0.35m, after.Costo);

        var location = after.Ubicaciones.Single().UbicacionId;
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/inventario/ajustes",
            new RegistrarAjuste(location, [new LineaAjuste(item.Id, 148.5m)], " "), Json, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync("/api/inventario/ajustes",
            new RegistrarAjuste(location, [new LineaAjuste(item.Id, 148.5m)], "Conteo mensual"), Json, Ct)).StatusCode);
        Assert.Equal(148.5m, (await ArticleAsync(admin, code)).Stock);
    }
}
