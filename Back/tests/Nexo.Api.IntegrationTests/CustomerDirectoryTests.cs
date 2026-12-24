using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Nexo.Application.Customers;

namespace Nexo.Api.IntegrationTests;

public sealed class CustomerDirectoryTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Directory_filters_in_database_and_saves_private_notes_and_contact()
    {
        var (tech, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var (admin, _) = await factory.LoginAsync("andres@nexogestion.app");
        const string root = "/api/clientes";
        var create = await tech.PostAsJsonAsync(root, new
        {
            nombre = "Ágata Núñez directorio", identificacion = "0919876540", tipo = "Natural",
            telefono = "099 756 4321", correo = "", direccion = "Av. de prueba",
        }, NexoApiFactory.Json, Ct);
        create.EnsureSuccessStatusCode();
        var id = await create.Content.ReadFromJsonAsync<Guid>(NexoApiFactory.Json, Ct);

        var result = await tech.GetFromJsonAsync<DirectoryPage>(root + "?q=AGATA%20NUNEZ&tipo=personas&orden=za&pagina=1&tamano=25", NexoApiFactory.Json, Ct);
        Assert.Equal(25, result!.Tamano);
        Assert.Equal(id, Assert.Single(result.Items).Id);
        var phone = await tech.GetFromJsonAsync<DirectoryPage>(root + "?q=0997564321", NexoApiFactory.Json, Ct);
        Assert.Equal(id, Assert.Single(phone!.Items).Id);

        var detail = await tech.GetFromJsonAsync<DirectoryDetail>($"{root}/{id}", NexoApiFactory.Json, Ct);
        Assert.Equal("Av. de prueba", detail!.Direccion);
        Assert.Empty(detail.Equipos);
        Assert.Equal(0, detail.Facturado);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync($"{root}/{id}", Ct)).StatusCode);
        (await tech.GetAsync(root + "/resumen", Ct)).EnsureSuccessStatusCode();
        var workshop = await tech.GetFromJsonAsync<DirectoryPage>(root + "?filtro=taller&orden=servicio", NexoApiFactory.Json, Ct);
        Assert.NotEmpty(workshop!.Items);
        Assert.All(workshop.Items, row => Assert.True(row.EquiposEnTaller > 0 && row.UltimoServicio is not null));
        var activeHistory = await tech.GetFromJsonAsync<DirectoryEvent[]>(
            $"{root}/{workshop.Items[0].Id}/historial?limite=5", NexoApiFactory.Json, Ct);
        Assert.Contains(activeHistory!, entry => entry.OrdenId.HasValue);
        var history = await tech.GetFromJsonAsync<DirectoryEvent[]>($"{root}/{id}/historial?limite=5", NexoApiFactory.Json, Ct);
        Assert.Equal("cliente", Assert.Single(history!).Tipo);

        (await tech.PatchAsJsonAsync($"{root}/{id}", new { correo = "directorio@ejemplo.test" }, NexoApiFactory.Json, Ct)).EnsureSuccessStatusCode();
        (await tech.PutAsJsonAsync($"{root}/{id}/notas", new { notas = "Nota privada", anteriores = "" }, NexoApiFactory.Json, Ct)).EnsureSuccessStatusCode();
        var stale = await tech.PutAsJsonAsync($"{root}/{id}/notas", new { notas = "Nota que no debe sobrescribir", anteriores = "" }, NexoApiFactory.Json, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        detail = await tech.GetFromJsonAsync<DirectoryDetail>($"{root}/{id}", NexoApiFactory.Json, Ct);
        Assert.Equal("Nota privada", detail!.Notas);
        Assert.Equal("directorio@ejemplo.test", detail.Correo);
        Assert.Equal("099 756 4321", detail.Telefono);

        // TecnoSur tiene Profesional, que no incluye la exportación completa: se le suma al plan solo mientras se revisa el archivo.
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync(root + "/exportar?q=agata", Ct)).StatusCode);
        var plan = (await admin.GetFromJsonAsync<JsonElement>("/api/v1/platform/plans", Ct)).EnumerateArray().Single(p => p.GetProperty("key").GetString() == "Professional");
        async Task Modules(params string[] extra)
        {
            var body = plan.Deserialize<Dictionary<string, object>>()!;
            body["modules"] = plan.GetProperty("modules").EnumerateArray().Where(m => m.GetProperty("included").GetBoolean()).Select(m => m.GetProperty("key").GetString()!).Concat(extra);
            (await admin.PutAsJsonAsync("/api/v1/platform/plans/Professional", body, Ct)).EnsureSuccessStatusCode();
        }
        await Modules("FullExport");
        HttpResponseMessage document;
        try { document = await tech.GetAsync(root + "/exportar?q=agata", Ct); }
        finally { await Modules(); }
        document.EnsureSuccessStatusCode();
        Assert.Equal(DirectoryWorkbook.Mime, document.Content.Headers.ContentType!.MediaType);
        using var zip = new ZipArchive(await document.Content.ReadAsStreamAsync(Ct));
        using var sheet = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var xml = await sheet.ReadToEndAsync(Ct);
        Assert.Contains("Ágata Núñez directorio", xml);
        Assert.DoesNotContain("Nota privada", xml);

        (await tech.PostAsync($"{root}/{id}/desactivar", null, Ct)).EnsureSuccessStatusCode();
        var after = await tech.GetFromJsonAsync<DirectoryPage>(root + "?q=agata", NexoApiFactory.Json, Ct);
        Assert.Empty(after!.Items);
    }

    [Fact]
    public async Task Import_validates_documents_and_rechecks_duplicates_on_confirmation()
    {
        var (tech, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var id = CUid("091456987");
        const string root = "/api/clientes/importar";
        var csv = $"Nombre;Identificación;Tipo;Teléfono;Correo;Dirección\nPersona de importación;{id};Persona;099 100 2000;;\nDuplicado;{id};Persona;;;\nDocumento inválido;0914569879;Persona;;;\n";
        // Cambiar el último dígito asegura que la tercera fila sea inválida.
        csv = csv.Replace("0914569879;Persona", (id[..9] + (id[^1] == '9' ? '8' : '9')) + ";Persona");
        var staged = await Upload(tech, root + "/validar", "clientes.csv", Encoding.UTF8.GetBytes(csv));
        Assert.Equal(1, staged.Validas);
        Assert.Equal(2, staged.ConErrores);
        Assert.Equal(0, staged.Importadas);
        var committed = await Upload(tech, root + "/confirmar", "clientes.csv", Encoding.UTF8.GetBytes(csv));
        Assert.Equal(1, committed.Importadas);
        Assert.Equal(0, (await Upload(tech, root + "/confirmar", "clientes.csv", Encoding.UTF8.GetBytes(csv))).Importadas);
        (await tech.GetAsync(root + "/plantilla", Ct)).EnsureSuccessStatusCode();
        var excel = await DirectoryWorkbook.Write(["Nombre", "Identificación", "Tipo"], WorkbookRows(), Ct);
        Assert.Equal(1, (await Upload(tech, root + "/validar", "clientes.xlsx", excel)).Validas);
    }

    [Theory]
    [InlineData("1790085783001", true)]
    [InlineData("1760001550001", true)]
    [InlineData("1760001040000", false)]
    [InlineData("1790085784001", true)]
    [InlineData("0900000000", false)]
    public void Verifier_handles_public_private_and_natural_documents(string value, bool expected)
    {
        Assert.Equal(expected, DirectoryImport.ValidDocument(value));
    }

    private static string CUid(string prefix)
    {
        var sum = prefix.Select((digit, i) =>
        {
            var term = (digit - '0') * (i % 2 == 0 ? 2 : 1);
            return term > 9 ? term - 9 : term;
        }).Sum();
        return prefix + (10 - sum % 10) % 10;
    }

    private static async IAsyncEnumerable<string[]> WorkbookRows()
    {
        await Task.CompletedTask;
        yield return ["Persona de Excel", CUid("091456986"), "Persona"];
    }

    private static async Task<DirectoryImportResult> Upload(HttpClient client, string route, string name, byte[] bytes)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes), "archivo", name);
        using var response = await client.PostAsync(route, form, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DirectoryImportResult>(NexoApiFactory.Json, Ct))!;
    }
}

