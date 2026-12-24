using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nexo.Application.Service;
using Nexo.Domain.Service;

namespace Nexo.Api.IntegrationTests;

public sealed class ServiceBoardTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    [Fact]
    public async Task Board_validates_transitions_and_versions_and_only_reverts_latest_move()
    {
        var ct = TestContext.Current.CancellationToken;
        var (client, auth) = await factory.LoginAsync("mvelez@tecnosur.ec");
        const string root = "/api/servicio";
        var catalog = (await client.GetFromJsonAsync<IntakeCatalog>(root + "/tipos-equipo", Json, ct))!;
        var customers = (await client.GetFromJsonAsync<IntakeCustomer[]>(root + "/recepcion/clientes", Json, ct))!;
        var serial = "TABLERO-" + Guid.NewGuid().ToString("N");
        var intake = new IntakeUpload(Guid.NewGuid(), customers[0].Id, catalog.Tipos[0].Id, auth.Session.User.Id,
            "Dell", "Latitude", serial, PowerAtIntake.NoProbado, [], [], null, "Falla el botón de alimentación",
            IntakePriority.Urgente, DateOnly.Parse(catalog.Hoy), 50m, 0, null, false, null, null, []);
        using var multipart = new MultipartFormDataContent();
        multipart.Add(JsonContent.Create(intake, options: Json), "datos");
        using var createdResponse = await client.PostAsync(root + "/ordenes/recepcion", multipart, ct);
        Assert.True(createdResponse.IsSuccessStatusCode, await createdResponse.Content.ReadAsStringAsync(ct));
        var created = (await createdResponse.Content.ReadFromJsonAsync<IntakeCreated>(Json, ct))!;
        var page = (await client.GetFromJsonAsync<BoardPage>(root + "/ordenes?q=alimentacion&prioridad=urgente", Json, ct))!;
        var order = Assert.Single(page.Items, item => item.Id == created.Id);
        Assert.Equal(0, order.DiasEnEstado);
        Assert.True(order.Urgente);
        var itemRoute = root + "/ordenes/" + order.Id;
        async Task<T> Post<T>(string route, object payload)
        {
            using var response = await client.PostAsJsonAsync(itemRoute + route, payload, Json, ct);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
            return (await response.Content.ReadFromJsonAsync<T>(Json, ct))!;
        }
        using var illegal = await client.PostAsJsonAsync(itemRoute + "/estado",
            new BoardMove(ServiceOrderStatus.Delivered, order.RowVersion, null, null, null), Json, ct);
        Assert.Equal(HttpStatusCode.Conflict, illegal.StatusCode);

        var diagnosing = await Post<BoardMoved>("/estado", new BoardMove(ServiceOrderStatus.Diagnosing, order.RowVersion, null, null, null));
        using var stale = await client.PostAsJsonAsync(itemRoute + "/estado",
            new BoardMove(ServiceOrderStatus.PendingApproval, order.RowVersion, new BoardQuote(50, "Reemplazar el botón"), null, null), Json, ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var empty = await client.PostAsJsonAsync(itemRoute + "/estado",
            new BoardMove(ServiceOrderStatus.PendingApproval, diagnosing.Orden.RowVersion, new BoardQuote(50, "Reparar"), null, null), Json, ct);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        var detailRoute = $"/api/v1/service/orders/{order.Id}";
        using var line = await client.PostAsJsonAsync(detailRoute + "/parts",
            new { description = "Reemplazar el botón", labor = true, quantity = 1, unitPrice = 50 }, ct);
        line.EnsureSuccessStatusCode();
        var detail = await client.GetFromJsonAsync<JsonElement>(detailRoute, ct);
        var quote = await Post<BoardMoved>("/estado", new BoardMove(ServiceOrderStatus.PendingApproval,
            detail.GetProperty("revision").GetUInt32(), new BoardQuote(50, "Reemplazar el botón"), null, null));
        Assert.Equal("Enviado", quote.Orden.EstadoPresupuesto);
        var accepted = await Post<BoardItem>("/presupuesto/respuesta", new BoardQuoteDecision(true, quote.Orden.RowVersion));
        var repair = await Post<BoardMoved>("/estado", new BoardMove(ServiceOrderStatus.Repairing, accepted.RowVersion, null, null, null));
        using var notLatest = await client.PostAsJsonAsync(itemRoute + "/deshacer", new BoardUndo(quote.EventoId), Json, ct);
        Assert.Equal(HttpStatusCode.Conflict, notLatest.StatusCode);
        var undone = await Post<BoardItem>("/deshacer", new BoardUndo(repair.EventoId));
        Assert.Equal(ServiceOrderStatus.PendingApproval, undone.Estado);
        Assert.Equal("Aprobado", undone.EstadoPresupuesto);

        var history = (await client.GetFromJsonAsync<BoardHistory>(root + "/historial-serie?serie=" + serial.ToLowerInvariant(), Json, ct))!;
        Assert.Equal(order.Id, Assert.Single(history.Items).Id);
        var board = (await client.GetFromJsonAsync<BoardView>(root + "/tablero?q=" + serial, Json, ct))!;
        Assert.Equal(6, board.Columnas.Count);
        Assert.Equal(order.Id, Assert.Single(board.Columnas.SelectMany(c => c.Items)).Id);
    }
}
