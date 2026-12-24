using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ImageMagick;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Nexo.Application.Common;
using Nexo.Application.Service;
using Nexo.Domain.Service;
using Nexo.Infrastructure.Persistence;
using Nexo.Infrastructure.Services;

namespace Nexo.Api.IntegrationTests;

/// <summary>Almacén en memoria para las pruebas. Con <see cref="Down"/> se comporta como S3 caído.</summary>
internal sealed class MemoryFileStore(bool down = false) : IFileStore
{
    private readonly ConcurrentDictionary<string, byte[]> _files = new();
    private void Check() { if (down) throw new FileStoreException("Sin conexión."); }
    public bool Enabled => true;
    public Task WriteAsync(string key, byte[] content, string mime, CancellationToken ct) { Check(); _files[key] = content; return Task.CompletedTask; }
    public Task<byte[]> ReadAsync(string key, CancellationToken ct) { Check(); return _files.TryGetValue(key, out var file) ? Task.FromResult(file) : throw new FileStoreException("NoSuchKey"); }
    public async Task<string?> PhotoAsync(string? pending, string? key, CancellationToken ct) =>
        pending ?? (key is null ? null : "data:image/jpeg;base64," + Convert.ToBase64String(await ReadAsync(key, ct)));
    public Task DeleteAsync(string? key) { if (key is not null) _files.TryRemove(key, out _); return Task.CompletedTask; }
    public Task DeleteCompanyAsync(Guid company)
    {
        foreach (var key in _files.Keys.Where(k => k.StartsWith($"empresas/{company}/", StringComparison.Ordinal))) _files.TryRemove(key, out _);
        return Task.CompletedTask;
    }
    public Task CheckAsync(CancellationToken ct) { Check(); return Task.CompletedTask; }
}

public sealed class FileStoreTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static byte[] Picture(IMagickColor<byte> color, MagickFormat format)
    {
        using var image = new MagickImage(color, 40, 30);
        return image.ToByteArray(format);
    }

    private async Task Move(IFileStore? store = null)
    {
        using var scope = factory.Services.CreateScope();
        await new MoveFilesJob(scope.ServiceProvider.GetRequiredService<ISystemDbContext>(), store ?? scope.ServiceProvider.GetRequiredService<IFileStore>(),
            TimeProvider.System, NullLogger<MoveFilesJob>.Instance).RunAsync(Ct);
    }

    private async Task<T> Database<T>(Func<NexoDbContext, Task<T>> read)
    {
        using var scope = factory.Services.CreateScope();
        return await read((NexoDbContext)scope.ServiceProvider.GetRequiredService<ISystemDbContext>());
    }

    [Fact]
    public async Task Intake_photos_and_signatures_look_the_same_after_moving_to_the_store()
    {
        var (client, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var catalog = (await client.GetFromJsonAsync<IntakeCatalog>("/api/servicio/tipos-equipo", Json, Ct))!;
        var customers = (await client.GetFromJsonAsync<IntakeCustomer[]>("/api/servicio/recepcion/clientes", Json, Ct))!;
        var type = catalog.Tipos.Single(t => t.Codigo == "router_red");
        using var form = new MultipartFormDataContent();
        form.Add(JsonContent.Create(new IntakeUpload(Guid.NewGuid(), customers[0].Id, type.Id, catalog.Tecnicos[0].Id, "TP-Link", "Archer", Guid.NewGuid().ToString("N"),
            PowerAtIntake.NoProbado, [], [], null, "Pierde la conexión al reiniciar.", IntakePriority.Normal, DateOnly.Parse(catalog.Hoy),
            50m, 0m, null, false, null, new() { ["mac"] = "AA:BB:CC:00:11:22" }, ["Frontal"]), options: Json), "datos");
        form.Add(new ByteArrayContent(Picture(MagickColors.Red, MagickFormat.Png)), "fotos[]", "router.png");
        form.Add(new ByteArrayContent(Picture(MagickColors.Blue, MagickFormat.Png)), "firma", "firma.png");
        using var response = await client.PostAsync("/api/servicio/ordenes/recepcion", form, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        var order = (await response.Content.ReadFromJsonAsync<IntakeCreated>(Json, Ct))!.Id;
        var files = (await client.GetFromJsonAsync<IntakeDetail>($"/api/servicio/ordenes/{order}/recepcion", Json, Ct))!.Archivos;
        Assert.Equal(2, files.Count);
        var receipt = $"/api/servicio/ordenes/{order}/comprobante?formato=ticket80";
        var before = new List<byte[]>();
        foreach (var file in files) before.Add(await client.GetByteArrayAsync(file.Url, Ct));
        var pdf = await client.GetByteArrayAsync(receipt, Ct);
        Task<int> InDatabase() => Database(db => db.ServiceIntakeImages.CountAsync(x => x.OrderId == order && x.Content != null && x.StorageKey == null, Ct));

        // S3 caído: nada se pierde ni cambia.
        await Move(new MemoryFileStore(down: true));
        Assert.Equal(2, await InDatabase());

        await Move();
        Assert.Equal(0, await InDatabase());
        Assert.Equal(2, await Database(db => db.ServiceIntakeImages.CountAsync(x => x.OrderId == order && x.Content == null && x.StorageKey != null, Ct)));
        for (var i = 0; i < files.Count; i++) Assert.Equal(before[i], await client.GetByteArrayAsync(files[i].Url, Ct));
        Assert.Equal(pdf.Length, (await client.GetByteArrayAsync(receipt, Ct)).Length);

        // Otra empresa sigue sin poder abrirlas.
        var (stranger, _) = await factory.LoginAsync("andres@nexogestion.app");
        Assert.False((await stranger.GetAsync(files[0].Url, Ct)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task Visit_and_ticket_files_open_after_moving_to_the_store()
    {
        var (client, auth) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var photo = Picture(MagickColors.Green, MagickFormat.Jpeg);
        var visit = await Database(db => db.Visits.Where(v => v.CompanyId == auth.Session.Workspace!.Id).Select(v => v.Id).FirstAsync(Ct));
        var file = Domain.Visits.VisitAttachment.FieldFile(auth.Session.Workspace!.Id, "Foto 1", "image/jpeg", photo, false, DateTimeOffset.UtcNow, auth.Session.User.Id);
        await Database(async db =>
        {
            var entry = db.Add(file);
            entry.Property("VisitId").CurrentValue = visit;
            return await db.SaveChangesAsync(Ct);
        });
        using var report = new MultipartFormDataContent
        {
            { new StringContent("La foto del reporte no aparece en el listado."), "contenido" }, { new StringContent("Error"), "tipo" },
            { new StringContent("servicio"), "modulo" }, { new StringContent("Alta"), "prioridad" }, { new StringContent("Foto que no aparece"), "asunto" },
        };
        using var created = await client.PostAsync("/api/soporte/tickets", report, Ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(Ct));
        var ticket = "/api/soporte/tickets/" + (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        using var message = new MultipartFormDataContent { { new StringContent("Adjunto la foto del equipo."), "contenido" } };
        var attached = new ByteArrayContent(photo);
        attached.Headers.ContentType = new("image/jpeg");
        message.Add(attached, "archivos", "equipo.jpg");
        (await client.PostAsync(ticket + "/mensajes", message, Ct)).EnsureSuccessStatusCode();
        var thread = await client.GetFromJsonAsync<JsonElement>(ticket + "/mensajes", Ct);
        var url = thread.GetProperty("entradas").EnumerateArray().Where(e => e.GetProperty("adjuntos").GetArrayLength() > 0)
            .Select(e => e.GetProperty("adjuntos")[0].GetProperty("url").GetString()!).Single();

        var usage = await Database(db => Nexo.Application.Platform.PlanLimits.StorageBytesAsync(db, auth.Session.Workspace.Id, Ct));
        await Move();
        Assert.False(await Database(db => db.Set<Domain.Visits.VisitAttachment>().AnyAsync(x => x.Id == file.Id && x.Content != null, Ct)));
        Assert.Equal(photo, await client.GetByteArrayAsync($"/api/visitas/{visit}/archivos/{file.Id}", Ct));
        Assert.Equal(photo, await client.GetByteArrayAsync(url, Ct));
        // Lo que está en S3 sigue contando para el espacio del plan.
        Assert.True(await Database(db => Nexo.Application.Platform.PlanLimits.StorageBytesAsync(db, auth.Session.Workspace.Id, Ct)) >= usage && usage >= photo.Length);
    }

    [Fact]
    public async Task Product_and_profile_photos_can_be_seen_replaced_and_removed()
    {
        var (client, auth) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        static string Data(byte[] jpeg) => "data:image/jpeg;base64," + Convert.ToBase64String(jpeg);
        string first = Data(Picture(MagickColors.Red, MagickFormat.Jpeg)), second = Data(Picture(MagickColors.Blue, MagickFormat.Jpeg));
        object Product(string? photo) => new { code = "FOTO-S3", name = "Producto con foto", category = "Accesorios", supplier = "Proveedor", cost = 1m, cashPrice = 2m, tracksSerial = false, minStock = 0m, photo };
        const string root = "/api/v1/catalog/products";
        using var created = await client.PostAsJsonAsync(root, Product(first), Ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(Ct));
        var id = (await created.Content.ReadFromJsonAsync<ProductInfo>(NexoApiFactory.Json, Ct))!.Id;
        async Task<string?> Shown() => (await client.GetFromJsonAsync<JsonElement>($"{root}/{id}", Ct)).GetProperty("photo").GetString();
        Task<string?> Key() => Database(db => db.Products.IgnoreQueryFilters().Where(p => p.Id == id && p.Photo == null).Select(p => p.PhotoKey).SingleOrDefaultAsync(Ct));
        var store = factory.Services.GetRequiredService<IFileStore>();

        await Move();
        var key = await Key();
        Assert.NotNull(key);
        Assert.Equal(first, await Shown());
        // Guardar sin tocar la foto la conserva; cambiarla borra la anterior de S3.
        (await client.PutAsJsonAsync($"{root}/{id}", Product(null), Ct)).EnsureSuccessStatusCode();
        Assert.Equal(first, await Shown());
        (await client.PutAsJsonAsync($"{root}/{id}", Product(second), Ct)).EnsureSuccessStatusCode();
        Assert.Equal(second, await Shown());
        await Assert.ThrowsAsync<FileStoreException>(() => store.ReadAsync(key, Ct));
        await Move();
        Assert.Equal(second, await Shown());
        (await client.PutAsJsonAsync($"{root}/{id}", Product(""), Ct)).EnsureSuccessStatusCode();
        await Move();
        Assert.Null(await Shown());

        async Task<string?> Avatar() => (await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/session", Ct)).GetProperty("user").GetProperty("photo").GetString();
        using var form = new MultipartFormDataContent { { new ByteArrayContent(Picture(MagickColors.Red, MagickFormat.Jpeg)), "archivo", "yo.jpg" } };
        (await client.PostAsync("/api/v1/profile/foto", form, Ct)).EnsureSuccessStatusCode();
        var avatar = await Avatar();
        Assert.StartsWith("data:image/jpeg;base64,", avatar);
        await Move();
        Assert.True(await Database(db => db.Users.AnyAsync(u => u.Id == auth.Session.User.Id && u.ProfilePhoto == null && u.ProfilePhotoKey != null, Ct)));
        Assert.Equal(avatar, await Avatar());
        (await client.DeleteAsync("/api/v1/profile/foto", Ct)).EnsureSuccessStatusCode();
        await Move();
        Assert.Null(await Avatar());
    }
}
