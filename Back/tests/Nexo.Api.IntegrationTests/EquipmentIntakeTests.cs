using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ImageMagick;
using Npgsql;
using Nexo.Application.Service;
using Nexo.Domain.Service;

namespace Nexo.Api.IntegrationTests;

public sealed class EquipmentIntakeTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    [Theory]
    [InlineData("490154203237518", true)]
    [InlineData("490154203237519", false)]
    [InlineData("49015420323751", false)]
    public void Imei_uses_luhn(string text, bool expected) => Assert.Equal(expected, IntakeRules.ValidImei(text));

    [Fact]
    public async Task Reception_validates_persists_encrypts_and_generates_receipts()
    {
        var ct = TestContext.Current.CancellationToken;
        var (client, auth) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var catalog = (await client.GetFromJsonAsync<IntakeCatalog>("/api/servicio/tipos-equipo", Json, ct))!;
        var customers = (await client.GetFromJsonAsync<IntakeCustomer[]>("/api/servicio/recepcion/clientes", Json, ct))!;
        var type = Assert.Single(catalog.Tipos, t => t.Codigo == "router_red");
        var secret = type.Campos.First(f => f.Tipo == IntakeFieldKind.Secreto).Clave;
        var request = new IntakeUpload(Guid.NewGuid(), customers.Single(c => c.Identificacion == "0923456781").Id, type.Id, catalog.Tecnicos.Single(t => t.Id == auth.Session.User.Id).Id,
            "TP-Link", "Archer AX55", Guid.NewGuid().ToString("N"), PowerAtIntake.NoProbado, [], [], null,
            "Pierde la conexión al reiniciar el equipo.", IntakePriority.Normal, DateOnly.Parse(catalog.Hoy),
            50m, 0m, null, false, null, new() { ["mac"] = "no es una MAC", [secret] = "example-secret-for-test" }, ["Frontal"]);

        async Task<HttpResponseMessage> Submit(IntakeUpload input, bool photo)
        {
            using var data = new MultipartFormDataContent();
            data.Add(JsonContent.Create(input, options: Json), "datos");
            if (photo)
            {
                using var image = new MagickImage(MagickColors.Red, 4, 3);
                data.Add(new ByteArrayContent(image.ToByteArray(MagickFormat.Png)), "fotos[]", "router.png");
            }
            return await client.PostAsync("/api/servicio/ordenes/recepcion", data, ct);
        }

        using var invalid = await Submit(request, false);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        request.Campos!["mac"] = "AA:BB:CC:00:11:22";
        using var signature = new MagickImage(MagickColors.Blue, 12, 5);
        using var signatureForm = new MultipartFormDataContent();
        signatureForm.Add(new ByteArrayContent(signature.ToByteArray(MagickFormat.Png)), "archivo", "firma.png");
        (await client.PutAsync("/api/v1/profile/firma", signatureForm, ct)).EnsureSuccessStatusCode();
        using var response = await Submit(request, true);
        (await client.DeleteAsync("/api/v1/profile/firma", ct)).EnsureSuccessStatusCode();
        var payload = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.IsSuccessStatusCode, payload);
        Assert.DoesNotContain("example-secret-for-test", payload);
        var created = JsonSerializer.Deserialize<IntakeCreated>(payload, Json)!;
        using var retry = await Submit(request, false);
        Assert.Equal(created.Id, (await retry.Content.ReadFromJsonAsync<IntakeCreated>(Json, ct))?.Id);
        var simultaneous = await Task.WhenAll(
            Submit(request with { SolicitudId = Guid.NewGuid(), EtiquetasFotos = [] }, false),
            Submit(request with { SolicitudId = Guid.NewGuid(), EtiquetasFotos = [] }, false));
        using var first = simultaneous[0];
        using var second = simultaneous[1];
        first.EnsureSuccessStatusCode();
        second.EnsureSuccessStatusCode();
        var firstCreated = (await first.Content.ReadFromJsonAsync<IntakeCreated>(Json, ct))!;
        var secondCreated = (await second.Content.ReadFromJsonAsync<IntakeCreated>(Json, ct))!;
        Assert.Equal(3, new[] { created.Codigo, firstCreated.Codigo, secondCreated.Codigo }.Distinct().Count());

        var detail = (await client.GetFromJsonAsync<IntakeDetail>($"/api/servicio/ordenes/{created.Id}/recepcion", Json, ct))!;
        Assert.Single(detail.Archivos);
        Assert.False(detail.Campos.ContainsKey(secret));
        using var pdf = await client.GetAsync($"/api/servicio/ordenes/{created.Id}/comprobante?formato=ticket80", ct);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        var pdfText = System.Text.Encoding.ASCII.GetString(await pdf.Content.ReadAsByteArrayAsync(ct));
        Assert.StartsWith("%PDF-", pdfText);
        Assert.Contains("/Recepcion Do", pdfText);
        using var publicClient = factory.CreateClient();
        using var tracking = await publicClient.GetAsync(new Uri(publicClient.BaseAddress!, created.SeguimientoUrl).AbsolutePath, ct);
        Assert.True(tracking.IsSuccessStatusCode, await tracking.Content.ReadAsStringAsync(ct));
        Assert.DoesNotContain("example-secret-for-test", await tracking.Content.ReadAsStringAsync(ct));

        await using var database = new NpgsqlConnection(factory.OwnerConnectionString);
        await database.OpenAsync(ct);
        await using var encrypted = new NpgsqlCommand(
            "select ciphertext from service_equipment_secrets where order_id = @id", database);
        encrypted.Parameters.AddWithValue("id", created.Id);
        var ciphertext = Assert.IsType<string>(await encrypted.ExecuteScalarAsync(ct));
        Assert.DoesNotContain("example-secret-for-test", ciphertext);

        var keysUrl = $"/api/servicio/ordenes/{created.Id}/secretos";
        var values = (await client.GetFromJsonAsync<Dictionary<string, string>>(keysUrl, Json, ct))!;
        Assert.Equal("example-secret-for-test", values[secret]);
        await using var audit = new NpgsqlCommand(
            "select count(*) from audit_logs where action = 'service.secrets_viewed' and entity_id = @id", database);
        audit.Parameters.AddWithValue("id", created.Id.ToString());
        Assert.Equal(1L, await audit.ExecuteScalarAsync(ct));

        var legacy = $"/api/v1/service/orders/{created.Id}";
        async Task Check(HttpResponseMessage r)
        {
            using (r) Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync(ct));
        }

        await Check(await client.PostAsJsonAsync(legacy + "/advance", new { status = "Diagnosing" }, Json, ct));
        await Check(await client.PutAsJsonAsync(legacy + "/work",
            new { diagnosis = "Prueba de red", workPerformed = "Configuración revisada", serviceCost = 50m }, Json, ct));
        await Check(await client.PostAsJsonAsync(legacy + "/parts",
            new { quantity = 1, description = "Configuración", unitPrice = 50m, labor = true }, Json, ct));
        await Check(await client.PostAsJsonAsync(legacy + "/advance", new { status = "PendingApproval" }, Json, ct));
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        await Check(await owner.PostAsJsonAsync(legacy + "/advance", new { status = "Repairing", approve = true }, Json, ct));
        await Check(await client.PutAsJsonAsync(legacy + "/checks/final-test", new { done = true }, Json, ct));
        await Check(await client.PostAsJsonAsync(legacy + "/advance", new { status = "ReadyForDelivery" }, Json, ct));

        var current = await client.GetFromJsonAsync<JsonElement>(legacy, Json, ct);
        var checkedKeys = current.GetProperty("requirements").EnumerateArray().Select(item => item.GetProperty("key").GetString()).ToArray();
        await Check(await owner.PostAsJsonAsync(legacy + "/deliver",
            new { checkedKeys, receiverName = "Cliente de prueba", receiverIdNumber = "0900000000", payment = "PaidAtCashier", signature = signature.ToByteArray(MagickFormat.Png),
                amount = current.GetProperty("balance").GetDecimal(), method = current.GetProperty("paymentMethods")[0].GetString() }, Json, ct));
        Assert.Equal(DBNull.Value, await encrypted.ExecuteScalarAsync(ct));
        Assert.Empty((await client.GetFromJsonAsync<Dictionary<string, string>>(keysUrl, Json, ct))!);
    }
}





