using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Nexo.Api.IntegrationTests;

public sealed class SupportTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Ticket_flow_scopes_access_and_excludes_internal_notes()
    {
        var (requester, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var (colleague, _) = await factory.LoginAsync("abajana@tecnosur.ec");
        var (manager, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var (admin, _) = await factory.LoginAsync("andres@nexogestion.app");
        using var report = Message("El equipo reportado no aparece en el listado de la aplicación.");
        report.Add(new StringContent("Error"), "tipo");
        report.Add(new StringContent("servicio"), "modulo");
        report.Add(new StringContent("Alta"), "prioridad");
        report.Add(new StringContent("Búsqueda de serie"), "asunto");
        using var created = await requester.PostAsync("/api/soporte/tickets", report, Ct);
        created.EnsureSuccessStatusCode();
        var target = await created.Content.ReadFromJsonAsync<JsonElement>(NexoApiFactory.Json, Ct);
        var id = target.GetProperty("id").GetGuid();
        var route = $"/api/soporte/tickets/{id}";
        var adminRoute = $"/api/admin/soporte/tickets/{id}";
        const string board = "/api/admin/soporte/tablero";
        Assert.Equal(HttpStatusCode.Forbidden,(await requester.GetAsync(board,Ct)).StatusCode);
        var snapshot = await admin.GetFromJsonAsync<JsonElement>(board,NexoApiFactory.Json,Ct);
        var row = snapshot.GetProperty("tickets").EnumerateArray().Single(t=>t.GetProperty("id").GetGuid()==id);
        Assert.Equal("Abierto",row.GetProperty("estado").GetString());
        Assert.True(row.GetProperty("unread").GetBoolean());
        Assert.Equal(8,snapshot.GetProperty("goal").GetInt32());
        Assert.True(snapshot.GetProperty("now").GetDateTimeOffset()>=row.GetProperty("creadoEn").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null,row.GetProperty("primeraRespuestaEn").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await colleague.GetAsync(route, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await requester.GetAsync(adminRoute, Ct)).StatusCode);
        using var company = await manager.GetAsync(route, Ct);
        company.EnsureSuccessStatusCode();
        Assert.False((await company.Content.ReadFromJsonAsync<JsonElement>(NexoApiFactory.Json, Ct)).GetProperty("puedeResponder").GetBoolean());

        (await admin.PatchAsJsonAsync(adminRoute, new { estado = "EnRevision" }, NexoApiFactory.Json, Ct)).EnsureSuccessStatusCode();
        using var note = Message("Información interna de diagnóstico.", true);
        var attachment = new ByteArrayContent([0xff, 0xd8, 0xff, 0xd9]);
        attachment.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        note.Add(attachment, "archivos", "interno.jpg");
        (await admin.PostAsync(adminRoute + "/mensajes", note, Ct)).EnsureSuccessStatusCode();
        var adminThread = await admin.GetFromJsonAsync<JsonElement>(adminRoute + "/mensajes", NexoApiFactory.Json, Ct);
        var privateMessage = adminThread.GetProperty("entradas").EnumerateArray().Single(e => e.GetProperty("esNotaInterna").GetBoolean());
        var afterNote = await admin.GetFromJsonAsync<JsonElement>(board,NexoApiFactory.Json,Ct);
        Assert.DoesNotContain("diagnóstico.",afterNote.ToString());
        Assert.Equal(JsonValueKind.Null,afterNote.GetProperty("tickets").EnumerateArray()
            .Single(t=>t.GetProperty("id").GetGuid()==id).GetProperty("ultimoSoporteEn").ValueKind);
        var privateId = privateMessage.GetProperty("adjuntos")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await requester.GetAsync(route + $"/adjuntos/{privateId}", Ct)).StatusCode);
        var thread = await requester.GetFromJsonAsync<JsonElement>(route + "/mensajes", NexoApiFactory.Json, Ct);
        Assert.DoesNotContain(thread.GetProperty("entradas").EnumerateArray(), e => e.GetProperty("esNotaInterna").GetBoolean());
        Assert.Contains(thread.GetProperty("entradas").EnumerateArray(), e =>
            e.GetProperty("contenido").ValueKind == JsonValueKind.String &&
            e.GetProperty("contenido").GetString()!.StartsWith("Recibimos tu reporte.", StringComparison.Ordinal));

        (await admin.PatchAsJsonAsync(adminRoute, new { estado = "EsperandoRespuesta" }, NexoApiFactory.Json, Ct)).EnsureSuccessStatusCode();
        (await requester.PostAsync(route + "/leido", null, Ct)).EnsureSuccessStatusCode();
        var summary = await requester.GetFromJsonAsync<JsonElement>("/api/soporte/resumen", NexoApiFactory.Json, Ct);
        Assert.True(summary.GetProperty("noLeidos").GetInt32() > 0);
        (await requester.PostAsync(route + "/mensajes", Message("Agrego los pasos para reproducirlo."), Ct)).EnsureSuccessStatusCode();
        (await admin.PatchAsJsonAsync(adminRoute, new { estado = "Resuelto" }, NexoApiFactory.Json, Ct)).EnsureSuccessStatusCode();
        (await requester.PostAsync(route + "/confirmar", null, Ct)).EnsureSuccessStatusCode();
        (await requester.PostAsJsonAsync(route + "/calificar", new { calificacion = 5 }, NexoApiFactory.Json, Ct)).EnsureSuccessStatusCode();
        var detail = await requester.GetFromJsonAsync<JsonElement>(route, NexoApiFactory.Json, Ct);
        Assert.Equal("Cerrado", detail.GetProperty("ticket").GetProperty("estado").GetString());
        Assert.Equal(5, detail.GetProperty("calificacion").GetInt32());
        (await requester.PostAsJsonAsync(route + "/reabrir", new { contenido = "El error volvió a ocurrir." }, NexoApiFactory.Json, Ct)).EnsureSuccessStatusCode();
        (await admin.GetAsync("/api/admin/soporte/resumen", Ct)).EnsureSuccessStatusCode();
        (await admin.GetAsync("/api/admin/soporte/tickets?prioridad=Alta&pagina=1", Ct)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Global_search_returns_only_allowed_groups()
    {
        var (tech, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var (admin, _) = await factory.LoginAsync("andres@nexogestion.app");
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/busqueda?q=ST&tipo=todo", Ct)).StatusCode);
        var response = await tech.GetFromJsonAsync<JsonElement>("/api/busqueda?q=ST-0001&tipo=ordenes", NexoApiFactory.Json, Ct);
        Assert.All(response.GetProperty("items").EnumerateArray(), row => Assert.Equal("ordenes", row.GetProperty("group").GetString()));
    }

    private static MultipartFormDataContent Message(string text, bool note = false)
    {
        var body = new MultipartFormDataContent();
        body.Add(new StringContent(text), "contenido");
        if (note) body.Add(new StringContent("true"), "esNotaInterna");
        return body;
    }
}

