using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Api.Modules;
using Nexo.Application.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ImageMagick;
using Nexo.Application.Service;
using Nexo.Application.Visits;
using Nexo.Domain.Visits;

namespace Nexo.Api.IntegrationTests;

public sealed class FieldVisitsTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private sealed class ReminderMail : IEmailSender
    {
        public List<EmailMessage> Inbox { get; } = [];
        public Task SendAsync(EmailMessage message, CancellationToken ct)
        {
            Inbox.Add(message);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Reminder_is_sent_only_once_for_tomorrow()
    {
        var ct = TestContext.Current.CancellationToken;
        var (tech, auth) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var customers = (await tech.GetFromJsonAsync<IntakeCustomer[]>("/api/servicio/recepcion/clientes", Json, ct))!;
        var today = (await tech.GetFromJsonAsync<FieldVisitSettings>("/api/visitas/configuracion", Json, ct))!.Hoy;
        // Mañana puede ser feriado: se agenda en un día libre y luego se reprograma para mañana.
        var (date, time) = await TestDates.FreeVisitSlotAsync(tech, auth.Session.User.Id, 5, ct);
        var body = new OnSiteRequest(customers.Single(c => c.Identificacion == "0923456781").Id, "Punto de prueba", "Instalación de red",
            date, time, 30, auth.Session.User.Id,
            "Configurar el equipo de red", 25, "Prueba", "0991234567", Recordatorio: true);
        var created = await tech.PostAsJsonAsync("/api/servicio/en-sitio", body, Json, ct);
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<OnSiteCreated>(Json, ct))!.VisitaId;
        var visit = (await tech.GetFromJsonAsync<FieldVisitDto>("/api/visitas/" + id, Json, ct))!;
        using var moved = await tech.PostAsJsonAsync($"/api/visitas/{id}/reprogramar",
            new { rowVersion = visit.RowVersion, motivo = "Prueba del recordatorio", fecha = today.AddDays(1), hora = "16:30:00" }, ct);
        Assert.True(moved.IsSuccessStatusCode, await moved.Content.ReadAsStringAsync(ct));
        var fake = new ReminderMail();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddSingleton<IEmailSender>(fake)));
        using var scope = host.Services.CreateScope();
        var job = scope.ServiceProvider.GetRequiredService<VisitReminderJob>();
        await job.RunAsync(ct);
        await job.RunAsync(ct);
        var email = Assert.Single(fake.Inbox, m => m.Subject.Contains(visit.Codigo) && m.ActionUrl != null);
        Assert.Contains("/seguimiento/visita#", email.ActionUrl);
    }

    [Fact]
    public async Task Only_administration_configures_checks_and_duplicate_entries_are_rejected()
    {
        var ct = TestContext.Current.CancellationToken;
        var (office, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var (tech, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        const string url = "/api/visitas/configuracion";
        var settings = (await tech.GetFromJsonAsync<FieldVisitSettings>(url, Json, ct))!;
        Assert.True(settings.Tipos["Instalacion"].Speed);
        Assert.Equal(3, settings.Tipos["Instalacion"].Checks.Length);
        Assert.Equal(2, settings.Tipos["Mantenimiento"].Checks.Length);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.PutAsJsonAsync(url, settings.Tipos, Json, ct)).StatusCode);
        (await office.PutAsJsonAsync(url, settings.Tipos, Json, ct)).EnsureSuccessStatusCode();
        settings.Tipos["Instalacion"] = new(["Red", " red "], true);
        Assert.Equal(HttpStatusCode.BadRequest, (await office.PutAsJsonAsync(url, settings.Tipos, Json, ct)).StatusCode);
    }

    [Fact]
    public async Task Assigned_technician_departs_arrives_and_signs_with_concurrency_and_tenant_guard()
    {
        var ct = TestContext.Current.CancellationToken;
        var (office, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var (tech, auth) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var customers = (await tech.GetFromJsonAsync<IntakeCustomer[]>("/api/servicio/recepcion/clientes", Json, ct))!;
        var catalog = (await tech.GetFromJsonAsync<IntakeCatalog>("/api/servicio/tipos-equipo", Json, ct))!;
        var date = DateOnly.Parse(catalog.Hoy).AddDays(40);
        const string root = "/api/visitas";
        using var scheduled = await office.PostAsJsonAsync(root,
            new FieldVisitSchedule(customers[0].Id, "Av. de prueba 123", "Instalacion", date, new TimeOnly(13, 0),
                60, auth.Session.User.Id, "Cliente", "0991234567", "Instalar conexión", 50), Json, ct);
        Assert.True(scheduled.IsSuccessStatusCode, await scheduled.Content.ReadAsStringAsync(ct));
        var visit = (await scheduled.Content.ReadFromJsonAsync<FieldVisitDto>(Json, ct))!;
        Assert.Equal(VisitStatus.Pending, visit.Estado);
        Assert.Null(visit.OrdenId);
        Assert.Null(visit.Orden);
        using var leaked = await tech.GetAsync(root + "?tecnicoId=" + Guid.NewGuid(), ct);
        Assert.Equal(HttpStatusCode.Forbidden, leaked.StatusCode);
        var resource = root + "/" + visit.Id;
        async Task<FieldVisitDto> Move(string action, uint version)
        {
            using var response = await tech.PostAsJsonAsync(resource + "/" + action, new FieldVisitVersion(version), Json, ct);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
            return (await response.Content.ReadFromJsonAsync<FieldVisitResponse>(Json, ct))!.Visita;
        }

        using var invalid = await tech.PostAsJsonAsync(resource + "/llegar", new FieldVisitVersion(visit.RowVersion), Json, ct);
        Assert.Equal(HttpStatusCode.Conflict, invalid.StatusCode);
        using var missingReason = await tech.PostAsJsonAsync(resource + "/cancelar",
            new { rowVersion = visit.RowVersion, motivo = "  " }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, missingReason.StatusCode);
        var departed = await Move("salir", visit.RowVersion);
        Assert.Equal(VisitStatus.Traveling, departed.Estado);
        using var stale = await tech.PostAsJsonAsync(resource + "/llegar", new FieldVisitVersion(visit.RowVersion), Json, ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var arrived = await Move("llegar", departed.RowVersion);
        Assert.Equal(VisitStatus.Started, arrived.Estado);

        using var incomplete = new MultipartFormDataContent();
        incomplete.Add(JsonContent.Create(new FieldVisitFinish(arrived.RowVersion, "Prueba", [], null, 0, null, null, null), options: Json), "datos");
        using var unsigned = await tech.PostAsync(resource + "/finalizar", incomplete, ct);
        Assert.Equal(HttpStatusCode.BadRequest, unsigned.StatusCode);

        using var data = new MultipartFormDataContent();
        data.Add(JsonContent.Create(new FieldVisitFinish(arrived.RowVersion, "Instalación completa", [], "100", 50, "Efectivo", "Cliente", null), options: Json), "datos");
        using var image = new MagickImage(MagickColors.Blue, 12, 8);
        data.Add(new ByteArrayContent(image.ToByteArray(MagickFormat.Png)), "firma", "firma.png");
        using var completed = await tech.PostAsync(resource + "/finalizar", data, ct);
        Assert.True(completed.IsSuccessStatusCode, await completed.Content.ReadAsStringAsync(ct));
        var result = (await completed.Content.ReadFromJsonAsync<FieldVisitResponse>(Json, ct))!.Visita;
        Assert.Equal(VisitStatus.Done, result.Estado);
        Assert.True(result.Firmada);
        Assert.Equal(50m, result.Cobrado);
        using var pdf = await tech.GetAsync(resource + "/informe", ct);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        var link = await tech.GetFromJsonAsync<JsonElement>(resource + "/enlace", ct);
        var token = link.GetProperty("url").GetString()!.Split('#').Last();
        using var guest = factory.CreateClient();
        const string shared = "/api/visitas/seguimiento/informe";
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(shared, ct)).StatusCode);
        guest.DefaultRequestHeaders.Add("X-Quote-Token", "invalid" + token);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(shared, ct)).StatusCode);
        guest.DefaultRequestHeaders.Remove("X-Quote-Token");
        guest.DefaultRequestHeaders.Add("X-Quote-Token", token);
        using var download = await guest.GetAsync(shared, ct);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        Assert.True(download.Headers.CacheControl?.NoStore);
        var content = System.Text.Encoding.Latin1.GetString(await pdf.Content.ReadAsByteArrayAsync(ct));
        Assert.StartsWith("%PDF-", content);
        Assert.DoesNotContain("Cédula:", content);
        Assert.DoesNotContain("No registrada", content);
    }

    [Fact]
    public async Task On_site_order_and_its_visit_are_recorded_together_and_conflicts_are_rejected()
    {
        var ct = TestContext.Current.CancellationToken;
        var (tech, auth) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var customers = (await tech.GetFromJsonAsync<IntakeCustomer[]>("/api/servicio/recepcion/clientes", Json, ct))!;
        var (date, time) = await TestDates.FreeVisitSlotAsync(tech, auth.Session.User.Id, 41, ct);
        var body = new OnSiteRequest(customers[0].Id, "Dirección de visita", "Instalación de red",
            date, time, 30, auth.Session.User.Id,
            "Instalar una toma de red", 25, "Prueba", "0991234567");
        const string route = "/api/servicio/en-sitio";
        var stock = Assert.Single((await tech.GetFromJsonAsync<OnSiteStock[]>(route + "/materiales?q=RJ45-C6", Json, ct))!);
        Assert.True(stock.Kit >= 1);
        using var noStock = await tech.PostAsJsonAsync(route,
            body with { Materiales = [new OnSiteMaterial(Guid.NewGuid(), 1)] }, Json, ct);
        Assert.Equal(HttpStatusCode.BadRequest, noStock.StatusCode);
        using var response = await tech.PostAsJsonAsync(route, body with { GuardarDireccion = "Punto de trabajo", Latitud = -2.18, Longitud = -79.9, ConfirmarWhatsapp = true, Abono = 5, Materiales = [new OnSiteMaterial(stock.Id, 1)] }, Json, ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        var created = (await response.Content.ReadFromJsonAsync<OnSiteCreated>(Json, ct))!;
        var order = await tech.GetFromJsonAsync<ServiceOrderDetail>("/api/v1/service/orders/" + created.OrdenId, Json, ct);
        var visit = await tech.GetFromJsonAsync<FieldVisitDto>("/api/visitas/" + created.VisitaId, Json, ct);
        Assert.Equal("EnSitio", order?.DeviceType);
        Assert.Equal(created.OrdenId, visit?.OrdenId);
        Assert.Equal(order?.Code, visit?.Orden);
        Assert.Equal(20m, visit?.Saldo);
        Assert.StartsWith("https://wa.me/593", created.Whatsapp);
        Assert.Equal(5m, order?.AdvancePaid);
        var reserved = Assert.Single(created.Reservas!);
        Assert.StartsWith("Kit de ", reserved.Ubicacion);
        var remaining = Assert.Single((await tech.GetFromJsonAsync<OnSiteStock[]>(route + "/materiales?q=RJ45-C6", Json, ct))!);
        Assert.Equal(stock.Kit - 1, remaining.Kit);
        var addresses = await tech.GetFromJsonAsync<SiteAddressDto[]>($"/api/clientes/{customers[0].Id}/direcciones", Json, ct);
        var address = Assert.Single(addresses!, entry => entry.Alias == "Punto de trabajo");
        Assert.Equal(-2.18, address.Latitud);
        using var overlap = await tech.PostAsJsonAsync(route, body with { GuardarDireccion = "Punto de trabajo", Latitud = -2.18, Longitud = -79.9, ConfirmarWhatsapp = true, Abono = 5, Materiales = [new OnSiteMaterial(stock.Id, 1)] }, Json, ct);
        Assert.Equal(HttpStatusCode.Conflict, overlap.StatusCode);
    }

    [Fact]
    public void Slots_skip_busy_and_elapsed_times_and_require_the_full_duration()
    {
        var busy = new FieldBusy[] { new(new TimeOnly(9, 30), new TimeOnly(10, 30), "Cliente") };
        var slots = FieldVisits.FindFreeSlots(new TimeOnly(8, 0), new TimeOnly(12, 0), 60, new TimeOnly(8, 5), busy);
        Assert.Equal(new[] { "08:30", "10:30", "11:00" }, slots);
        Assert.Empty(FieldVisits.FindFreeSlots(new TimeOnly(8, 0), new TimeOnly(9, 0), 90, TimeOnly.MinValue, []));
    }
}
