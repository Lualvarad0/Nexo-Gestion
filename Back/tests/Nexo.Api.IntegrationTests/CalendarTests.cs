using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Nexo.Api.IntegrationTests;

public sealed class CalendarTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static async Task<Guid> PersonAsync(HttpClient client, string name)
    {
        var options = await client.GetFromJsonAsync<JsonElement>("/api/v1/calendar/options", Ct);
        return options.GetProperty("people").EnumerateArray().First(p => p.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Calendar_combines_events_visits_and_pickups_for_managers()
    {
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var items = await owner.GetFromJsonAsync<JsonElement>("/api/v1/calendar?from=2026-11-30&to=2026-12-12", Ct);
        var kinds = items.EnumerateArray().Select(i => i.GetProperty("kind").GetString()).ToHashSet();
        Assert.Contains("Event", kinds);
        Assert.Contains("Visit", kinds);
        Assert.Contains("ExpectedReception", kinds);
        var december = await owner.GetFromJsonAsync<JsonElement>("/api/v1/calendar?from=2026-12-01&to=2026-12-31", Ct);
        Assert.Contains(december.EnumerateArray(), i => i.GetProperty("title").GetString() == "Navidad" && i.GetProperty("blocks").GetBoolean());
    }

    [Fact]
    public async Task Sales_staff_only_sees_their_events_company_events_and_their_modules()
    {
        var (kevin, _) = await factory.LoginAsync("kjaramillo@tecnosur.ec");
        var items = await kevin.GetFromJsonAsync<JsonElement>("/api/v1/calendar?from=2026-11-30&to=2026-12-12", Ct);
        var titles = items.EnumerateArray().Select(i => i.GetProperty("title").GetString()).ToList();
        Assert.Contains("Comité semanal de ventas", titles);
        Assert.Contains("Reunión general de personal", titles);
        Assert.DoesNotContain("Revisión de garantías Epson", titles);
        Assert.DoesNotContain(items.EnumerateArray(), i => i.GetProperty("kind").GetString() == "ExpectedReception");
    }

    [Fact]
    public async Task Conflicts_are_detected_with_suggestions_and_fixed_events_need_management()
    {
        var (supervisor, _) = await factory.LoginAsync("dtorres@tecnosur.ec");
        var kevin = await PersonAsync(supervisor, "Kevin Jaramillo");
        var me = await PersonAsync(supervisor, "Daniela Torres");

        var check = await supervisor.PostAsJsonAsync("/api/v1/calendar/conflicts", new
        {
            date = "2026-12-01", start = "15:30", end = "16:30", allDay = false, responsibleId = me, participants = new[] { kevin },
        }, Ct);
        var result = await check.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Contains(result.GetProperty("conflicts").EnumerateArray(), c => c.GetProperty("why").GetString()!.Contains("Comité semanal de ventas"));
        Assert.NotEmpty(result.GetProperty("suggestions").EnumerateArray());

        var holiday = await supervisor.PostAsJsonAsync("/api/v1/calendar/conflicts", new
        {
            date = "2026-12-25", start = "10:00", end = "11:00", allDay = false, responsibleId = me, participants = Array.Empty<Guid>(),
        }, Ct);
        Assert.Contains((await holiday.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("conflicts").EnumerateArray(),
            c => c.GetProperty("why").GetString()!.StartsWith("Festivo"));

        var created = await supervisor.PostAsJsonAsync("/api/v1/calendar/events", new
        {
            title = "Revisión de metas de diciembre", type = "VirtualMeeting", date = TestDates.InDays(20), start = "17:00", end = "17:30", allDay = false,
            responsibleUserId = me, participants = new[] { kevin }, guests = new[] { new { name = "Proveedor Lenovo", email = "canal@lenovo.test" } },
            platform = "Google Meet", link = "https://meet.google.com/abc-defg-hij", notify = true,
        }, Ct);
        created.EnsureSuccessStatusCode();

        var noLink = await supervisor.PostAsJsonAsync("/api/v1/calendar/events", new
        {
            title = "Sin enlace", type = "VirtualMeeting", date = TestDates.InDays(20), start = "17:00", end = "17:30", allDay = false,
            responsibleUserId = me, participants = Array.Empty<Guid>(), notify = false,
        }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, noLink.StatusCode);

        var (kevinClient, _) = await factory.LoginAsync("kjaramillo@tecnosur.ec");
        var fixedBySales = await kevinClient.PostAsJsonAsync("/api/v1/calendar/events", new
        {
            title = "Cierre", type = "CompanyEvent", date = TestDates.InDays(25), start = "08:00", end = "09:00", allDay = false,
            responsibleUserId = kevin, participants = Array.Empty<Guid>(), notify = false,
        }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, fixedBySales.StatusCode);
    }
}
