using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace Nexo.Api.IntegrationTests;

public sealed class AuthAndPermissionTests(NexoApiFactory factory)
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Technician_has_no_catalog_and_gets_403_from_api()
    {
        var (client, auth) = await factory.LoginAsync("mvelez@tecnosur.ec");
        Assert.DoesNotContain("Inventory.View", auth.Session.Permissions);
        Assert.Contains("Tools.View", auth.Session.Permissions);
        Assert.Contains("Service.Edit", auth.Session.Permissions);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/catalog/products", Ct)).StatusCode);
        var problem = await (await client.GetAsync("/api/v1/catalog/products", Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("Acceso denegado", problem.GetProperty("title").GetString());

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/service/summary", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/tools", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/tools/repair-stock", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/platform/dashboard", Ct)).StatusCode);
    }

    [Fact]
    public async Task Technician_creates_edits_and_deletes_a_tool_with_history()
    {
        var (client, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var code = $"TOOL-{Guid.NewGuid():N}";
        var body = new { code, name = "Herramienta de prueba", type = "Pruebas", status = "Available", location = "Taller" };
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/tools", body, Ct)).StatusCode);

        var rows = await client.GetFromJsonAsync<JsonElement>("/api/v1/tools?type=Pruebas", Ct);
        var tool = Assert.Single(rows.EnumerateArray(), x => x.GetProperty("code").GetString() == code.ToUpperInvariant());
        var id = tool.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PutAsJsonAsync($"/api/v1/tools/{id}", body with { status = "Maintenance" }, Ct)).StatusCode);

        var maintenance = await client.GetFromJsonAsync<JsonElement>("/api/v1/tools?status=Maintenance&type=Pruebas", Ct);
        var updated = Assert.Single(maintenance.EnumerateArray(), x => x.GetProperty("id").GetGuid() == id);
        Assert.Equal(2, updated.GetProperty("history").GetArrayLength());
        // Inventario: las herramientas ya no se borran (se dan de baja y conservan su historial).
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/v1/tools/{id}", Ct)).StatusCode);
        var remaining = await client.GetFromJsonAsync<JsonElement>("/api/v1/tools?type=Pruebas", Ct);
        Assert.Contains(remaining.EnumerateArray(), x => x.GetProperty("id").GetGuid() == id);
    }

    [Fact]
    public async Task Wrong_password_is_rejected_in_spanish()
    {
        var response = await factory.MobileClient().PostAsJsonAsync("/api/v1/auth/login",
            new { email = "sfranco@tecnosur.ec", password = "incorrecta" }, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("Correo o contraseña incorrectos.", body.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Account_locks_after_seven_failed_attempts()
    {
        var client = factory.MobileClient();
        for (var i = 0; i < 6; i++)
        {
            var attempt = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "jcevallos@tecnosur.ec", password = "mala-clave" }, Ct);
            var error = await attempt.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal("auth.invalid_credentials", error.GetProperty("code").GetString());
        }
        await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "jcevallos@tecnosur.ec", password = "mala-clave" }, Ct);
        var response = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "jcevallos@tecnosur.ec", password = NexoApiFactory.SeedPassword }, Ct);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("auth.locked_out", body.GetProperty("code").GetString());
        Assert.Equal("Demasiados intentos. Intenta de nuevo en 15 minutos", body.GetProperty("detail").GetString());
        var wrong = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "jcevallos@tecnosur.ec", password = "mala-clave" }, Ct);
        var hidden = await wrong.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("auth.invalid_credentials", hidden.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Refresh_token_rotates_and_reuse_revokes_the_session()
    {
        var (client, auth) = await factory.LoginAsync("dtorres@tecnosur.ec");
        var first = auth.RefreshToken!;

        var rotated = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = first }, Ct);
        rotated.EnsureSuccessStatusCode();
        var second = (await rotated.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json, Ct))!;
        Assert.NotNull(second.RefreshToken);
        Assert.NotEqual(first, second.RefreshToken);

        // Fuera del margen de reintento, presentar el token ya rotado se trata como robo.
        await using (var connection = new NpgsqlConnection(factory.OwnerConnectionString))
        {
            await connection.OpenAsync(Ct);
            await using var cmd = new NpgsqlCommand("update user_sessions set last_refreshed_at = now() - interval '5 minutes' " +
                                                    "where refresh_token_hash is not null and previous_refresh_token_hash is not null", connection);
            await cmd.ExecuteNonQueryAsync(Ct);
        }
        var reuse = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = first }, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);

        // La sesión completa quedó revocada: ni el token nuevo ni el access token sirven.
        var afterReuse = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = second.RefreshToken }, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", second.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/session", Ct)).StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_access_token_immediately()
    {
        var (client, _) = await factory.LoginAsync("kjaramillo@tecnosur.ec");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/session", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/logout", new { }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/session", Ct)).StatusCode);
    }

    [Fact]
    public async Task Superadmin_manages_companies_but_cannot_read_operational_data()
    {
        var (client, auth) = await factory.LoginAsync("andres@nexogestion.app");
        Assert.True(auth.Session.User.IsPlatformAdmin);
        Assert.Null(auth.Session.Workspace);

        var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/v1/platform/dashboard", Ct);
        Assert.True(dashboard.GetProperty("active").GetInt32() >= 4);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/catalog/products", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/service/orders", Ct)).StatusCode);
    }

    [Fact]
    public async Task Owner_email_is_checked_before_creating_the_invitation()
    {
        var (client, _) = await factory.LoginAsync("andres@nexogestion.app");
        var trusted = await client.GetFromJsonAsync<JsonElement>("/api/v1/platform/email-check?email=dueno@ejemplo.test", Ct);
        Assert.True(trusted.GetProperty("valid").GetBoolean());
        var malformed = await client.GetFromJsonAsync<JsonElement>("/api/v1/platform/email-check?email=dueno@ejemplo", Ct);
        Assert.False(malformed.GetProperty("valid").GetBoolean());
        Assert.Equal("Malformed", malformed.GetProperty("status").GetString());

        var companies = await client.GetFromJsonAsync<JsonElement>("/api/v1/platform/companies?search=climatec", Ct);
        var filtered = await client.GetFromJsonAsync<JsonElement>("/api/v1/platform/companies?search=climatec&includeTestSpaces=false", Ct);
        var climatecId = Assert.Single(companies.EnumerateArray()).GetProperty("id").GetGuid();
        Assert.Equal(climatecId, Assert.Single(filtered.EnumerateArray()).GetProperty("id").GetGuid());
        var invalid = await client.PostAsJsonAsync($"/api/v1/platform/companies/{climatecId}/owner-invitation",
            new { fullName = "Dueño", email = "dueno@ejemplo", role = "CompanyOwner" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Contains("formato", await invalid.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Support_access_requires_reason_is_read_only_and_audited()
    {
        var (client, _) = await factory.LoginAsync("sofia.ortega@nexogestion.app");
        var companies = await client.GetFromJsonAsync<JsonElement>("/api/v1/platform/companies?search=climatec", Ct);
        var climatecId = companies[0].GetProperty("id").GetGuid();

        var noReason = await client.PostAsJsonAsync($"/api/v1/platform/companies/{climatecId}/support-access",
            new { reason = "", durationMinutes = 30 }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);

        var started = await client.PostAsJsonAsync($"/api/v1/platform/companies/{climatecId}/support-access",
            new { reason = "Revisión de ticket #4900", durationMinutes = 30, ticket = "#4900" }, Ct);
        started.EnsureSuccessStatusCode();
        var support = (await started.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json, Ct))!;
        Assert.NotNull(support.Session.Support);
        client.DefaultRequestHeaders.Authorization = new("Bearer", support.AccessToken);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/catalog/products", Ct)).StatusCode);
        var write = await client.PostAsJsonAsync("/api/v1/catalog/products", new
        {
            code = "SOP-1", name = "No permitido", category = "Repuestos", supplier = "X", cost = 1m, cashPrice = 2m, minStock = 0,
        }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/platform/dashboard", Ct)).StatusCode);

        var ended = await client.PostAsync("/api/v1/auth/support/end", null, Ct);
        ended.EnsureSuccessStatusCode();
        var platform = (await ended.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json, Ct))!;
        client.DefaultRequestHeaders.Authorization = new("Bearer", platform.AccessToken);
        var audit = await client.GetFromJsonAsync<JsonElement>($"/api/v1/platform/audit?category=SupportAccess&companyId={climatecId}", Ct);
        Assert.Equal(2, audit.GetArrayLength());
    }
}
