using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexo.Application.Calendar;

namespace Nexo.Api.IntegrationTests;

public sealed class ProfileTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_member_edits_their_profile_and_sees_companies_and_sessions()
    {
        var (client, _) = await factory.LoginAsync("gsuarez@tecnosur.ec");
        var profile = await client.GetFromJsonAsync<JsonElement>("/api/v1/profile", Ct);
        Assert.Equal("Gabriela Suárez", profile.GetProperty("fullName").GetString());
        Assert.Contains(profile.GetProperty("memberships").EnumerateArray(), m => m.GetProperty("company").GetString() == "TecnoSur" && m.GetProperty("current").GetBoolean());
        Assert.Contains(profile.GetProperty("sessions").EnumerateArray(), s => s.GetProperty("current").GetBoolean());

        var invalid = await client.PutAsJsonAsync("/api/v1/profile", new { fullName = "", idNumber = "123", emailNotifications = true }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var saved = await client.PutAsJsonAsync("/api/v1/profile", new
        {
            fullName = "Gabriela Suárez Vera", idNumber = "0923456780", phone = "0991 234 567", jobTitle = "Asesora comercial", city = "Samborondón",
            emailNotifications = false,
        }, Ct);
        saved.EnsureSuccessStatusCode();
        var updated = await saved.Content.ReadFromJsonAsync<JsonElement>(Ct);
        foreach (var field in new[] { "idNumber", "phone", "jobTitle" })
            Assert.Equal(profile.GetProperty(field).GetString(), updated.GetProperty(field).GetString());
        Assert.False(updated.GetProperty("emailNotifications").GetBoolean());

        var session = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/session", Ct);
        Assert.Equal("Gabriela Suárez Vera", session.GetProperty("user").GetProperty("fullName").GetString());

        // Se restablece el nombre para no afectar a otras pruebas.
        (await client.PutAsJsonAsync("/api/v1/profile", new { fullName = "Gabriela Suárez", emailNotifications = true }, Ct)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Changing_the_password_needs_the_current_one()
    {
        var (client, _) = await factory.LoginAsync("balvarado@tecnosur.ec");
        var wrong = await client.PostAsJsonAsync("/api/v1/profile/password", new { currentPassword = "Incorrecta123", newPassword = "NuevaClave2026!" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        var weak = await client.PostAsJsonAsync("/api/v1/profile/password", new { currentPassword = "x", newPassword = "corta" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
    }

    [Fact]
    public void Ecuador_holidays_follow_the_moving_rules()
    {
        var y2026 = EcuadorHolidays.For(2026);
        Assert.Contains(y2026, h => h.Name == "Viernes Santo" && h.Date == new DateOnly(2026, 4, 3));
        Assert.Equal(2, y2026.Count(h => h.Name == "Carnaval" && h.Date.Month == 2));
        // 24 de mayo de 2026 es domingo: se descansa el lunes 25.
        Assert.Contains(y2026, h => h.Name == "Batalla de Pichincha" && h.Date == new DateOnly(2026, 5, 25) && h.MovedFrom == new DateOnly(2026, 5, 24));
        Assert.Contains(y2026, h => h.Name == "Navidad" && h.Date == new DateOnly(2026, 12, 25));
        Assert.Equal(new DateOnly(2027, 3, 28), EcuadorHolidays.Easter(2027));
    }

    [Fact]
    public async Task The_calendar_shows_national_holidays()
    {
        var (client, _) = await factory.LoginAsync("kjaramillo@tecnosur.ec");
        var items = await client.GetFromJsonAsync<JsonElement>("/api/v1/calendar?from=2026-12-01&to=2026-12-31", Ct);
        Assert.Contains(items.EnumerateArray(), i => i.GetProperty("kind").GetString() == "NationalHoliday" && i.GetProperty("title").GetString() == "Navidad");
    }

    [Fact]
    public async Task Notification_preferences_are_saved_for_the_current_user()
    {
        var (client, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var path = "/api/v1/profile/notificaciones";
        var before = await client.GetFromJsonAsync<JsonElement>(path, Ct);
        var channels = before.GetProperty("channels");
        var options = new { channels, quiet = true, start = "21:00", end = "06:00" };
        (await client.PutAsJsonAsync(path, options, Ct)).EnsureSuccessStatusCode();
        var saved = await client.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.True(saved.GetProperty("quiet").GetBoolean());
        Assert.Equal("21:00", saved.GetProperty("start").GetString());
        Assert.Equal(7, saved.GetProperty("channels").EnumerateObject().Count());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(path, options with { end = "21:00" }, Ct)).StatusCode);
    }
}
