using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Infrastructure.Identity;
using Npgsql;

namespace Nexo.Api.IntegrationTests;

/// <summary>
/// Modo soporte como lo vive el navegador: dos cookies, la de Plataforma y la de soporte. Las clases que abren accesos van en la
/// misma colección porque cada superadministrador solo puede tener uno.
/// </summary>
[Collection(OneAtATime)]
public sealed class SupportSessionTests(NexoApiFactory factory)
{
    public const string OneAtATime = "Accesos de soporte";
    private const string Admin = "sofia.ortega@nexogestion.app";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Browser() => factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static async Task<AuthResponse> Auth(HttpClient http, HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json, Ct))!;
        http.DefaultRequestHeaders.Authorization = new("Bearer", auth.AccessToken);
        return auth;
    }

    private static Task<HttpResponseMessage> Refresh(HttpClient http, bool? support) => http.PostAsJsonAsync("/api/v1/auth/refresh", new { support }, Ct);

    private static async Task<string> Code(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString()!;

    private async Task<(HttpClient Http, AuthResponse Platform, Guid Company)> SignIn()
    {
        var http = Browser();
        var platform = await Auth(http, await http.PostAsJsonAsync("/api/v1/auth/login", new { email = Admin, password = NexoApiFactory.SeedPassword }, Ct));
        var company = (await http.GetFromJsonAsync<JsonElement>("/api/v1/platform/companies?search=tecnosur", Ct))[0].GetProperty("id").GetGuid();
        return (http, platform, company);
    }

    private static Task<HttpResponseMessage> Enter(HttpClient http, Guid company, string reason) =>
        http.PostAsJsonAsync($"/api/v1/platform/companies/{company}/support-access", new { reason, ticket = "#T-214" }, Ct);

    private static Guid Grant(AuthResponse auth) => auth.Session.Support!.Value.GetProperty("grantId").GetGuid();

    private async Task Sql(string sql, Guid grant)
    {
        await using var connection = new NpgsqlConnection(factory.OwnerConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", grant);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private Task Expire(Guid grant) => Sql("""
        update support_access_grants set started_at = now() - interval '61 minutes', expires_at = now() - interval '1 minute' where id = @id;
        update user_sessions set expires_at = now() - interval '1 minute' where support_grant_id = @id;
        """, grant);

    private async Task<string[]> Audit(HttpClient http, Guid grant)
    {
        await using var connection = new NpgsqlConnection(factory.OwnerConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("select action from audit_logs where entity_id = @id order by occurred_at", connection);
        command.Parameters.AddWithValue("id", grant.ToString());
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var actions = new List<string>();
        while (await reader.ReadAsync(Ct)) actions.Add(reader.GetString(0));
        return [.. actions];
    }

    [Fact]
    public async Task Entering_and_leaving_keeps_the_platform_session()
    {
        var (http, platform, company) = await SignIn();
        var support = await Auth(http, await Enter(http, company, "Revisar un cierre"));
        var info = support.Session.Support!.Value;
        Assert.True(info.GetProperty("readOnly").GetBoolean());
        Assert.Equal(TimeSpan.FromMinutes(60), info.GetProperty("expiresAt").GetDateTimeOffset() - info.GetProperty("startedAt").GetDateTimeOffset());
        var claims = JsonDocument.Parse(Convert.FromBase64String(Pad(support.AccessToken.Split('.')[1]))).RootElement;
        Assert.Equal("Revisar un cierre", claims.GetProperty("support_reason").GetString());
        Assert.Equal("#T-214", claims.GetProperty("support_ticket").GetString());

        // El token de Plataforma sigue vivo y cada cookie renueva solo su sesión.
        http.DefaultRequestHeaders.Authorization = new("Bearer", platform.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/v1/platform/dashboard", Ct)).StatusCode);
        Assert.Null((await Auth(http, await Refresh(http, false))).Session.Support);
        Assert.NotNull((await Auth(http, await Refresh(http, true))).Session.Support);
        Assert.NotNull((await Auth(http, await Refresh(http, null))).Session.Support);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/v1/platform/dashboard", Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/v1/catalog/products", Ct)).StatusCode);
        var activity = (await http.GetFromJsonAsync<JsonElement>("/api/v1/auth/support", Ct)).GetProperty("open");
        Assert.Equal(1, activity.GetProperty("reads").GetInt32());
        Assert.Equal(0, activity.GetProperty("changes").GetInt32());

        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsync("/api/v1/auth/support/end", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/v1/catalog/products", Ct)).StatusCode);
        Assert.Null((await Auth(http, await Refresh(http, null))).Session.Support);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/v1/platform/dashboard", Ct)).StatusCode);
        Assert.Equal(["support.started", "support.ended"], await Audit(http, Grant(support)));
    }

    [Fact]
    public async Task Signing_out_of_support_keeps_the_platform_session_but_not_the_other_way_round()
    {
        var (http, _, company) = await SignIn();
        await Auth(http, await Enter(http, company, "Cerrar sesión en soporte"));
        await http.PostAsync("/api/v1/auth/logout", null, Ct);
        Assert.Null((await Auth(http, await Refresh(http, null))).Session.Support);

        var second = await Auth(http, await Enter(http, company, "Cerrar sesión en Plataforma"));
        await Auth(http, await Refresh(http, false));
        await http.PostAsync("/api/v1/auth/logout", null, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(http, null)).StatusCode);
        Assert.Equal(["support.started", "support.ended"], await Audit(http, Grant(second)));
    }

    [Fact]
    public async Task Only_one_session_can_be_open_and_it_can_be_resumed()
    {
        var (http, platform, company) = await SignIn();
        var first = await Auth(http, await Enter(http, company, "Primera sesión"));
        http.DefaultRequestHeaders.Authorization = new("Bearer", platform.AccessToken);
        var again = await Enter(http, company, "Segunda sesión");
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("support.already_open", await Code(again));
        Assert.Equal("TecnoSur", (await http.GetFromJsonAsync<JsonElement>("/api/v1/auth/support", Ct)).GetProperty("open").GetProperty("companyName").GetString());

        var resumed = await Auth(http, await http.PostAsync("/api/v1/auth/support/resume", null, Ct));
        Assert.Equal(Grant(first), Grant(resumed));
        await http.PostAsync("/api/v1/auth/support/end", null, Ct);
        http.DefaultRequestHeaders.Authorization = new("Bearer", platform.AccessToken);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsync("/api/v1/auth/support/resume", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task An_expired_session_names_the_company_and_is_recorded_once()
    {
        var (http, _, company) = await SignIn();
        var support = await Auth(http, await Enter(http, company, "Dejar vencer"));
        await Expire(Grant(support));
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/v1/catalog/products", Ct)).StatusCode);

        var refresh = await Refresh(http, true);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        var problem = await refresh.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("support.expired", problem.GetProperty("code").GetString());
        Assert.Contains("La sesión de soporte en TecnoSur terminó", problem.ToString());
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<SupportSessions>().RunAsync(Ct);
        Assert.Equal(["support.started", "support.expired"], await Audit(http, Grant(support)));
        Assert.Null((await Auth(http, await Refresh(http, null))).Session.Support);
    }

    [Fact]
    public async Task The_minutely_job_closes_what_nobody_came_back_to()
    {
        var (http, platform, company) = await SignIn();
        var support = await Auth(http, await Enter(http, company, "Pestaña cerrada"));
        await Expire(Grant(support));
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<SupportSessions>().RunAsync(Ct);
        Assert.Equal(["support.started", "support.expired"], await Audit(http, Grant(support)));
        http.DefaultRequestHeaders.Authorization = new("Bearer", platform.AccessToken);
        var summary = await http.GetFromJsonAsync<JsonElement>("/api/plataforma/auditoria/resumen", Ct);
        Assert.Equal("vencida", summary.GetProperty("sessions").EnumerateArray().Single(s => s.GetProperty("id").GetGuid() == Grant(support)).GetProperty("state").GetString());
    }

    [Fact]
    public async Task Every_write_is_rejected()
    {
        var (http, _, company) = await SignIn();
        await Auth(http, await Enter(http, company, "Probar escrituras"));
        var paths = factory.Services.GetServices<Microsoft.AspNetCore.Routing.EndpointDataSource>().SelectMany(s => s.Endpoints)
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.IHttpMethodMetadata>()?.HttpMethods ?? []).Select(m => (Method: m, Path: "/" + e.RoutePattern.RawText!.TrimStart('/'))))
            .Where(e => e.Method is "POST" or "PUT" or "PATCH" or "DELETE" && e.Path.StartsWith("/api", StringComparison.Ordinal) &&
                e.Path is not ("/api/v1/auth/support/end" or "/api/v1/auth/support/extend" or "/api/v1/auth/logout" or "/api/v1/auth/refresh")).Distinct().ToList();
        Assert.True(paths.Count > 100, $"Solo {paths.Count} rutas");
        var allowed = new List<string>();
        foreach (var (method, path) in paths)
        {
            var url = System.Text.RegularExpressions.Regex.Replace(path, @"\{[^}]+\}", Guid.Empty.ToString());
            using var request = new HttpRequestMessage(new HttpMethod(method), url) { Content = JsonContent.Create(new { }) };
            using var response = await http.SendAsync(request, Ct);
            if (response.StatusCode != HttpStatusCode.Forbidden || await Code(response) != "support.read_only") allowed.Add($"{method} {path} {(int)response.StatusCode}");
        }
        Assert.Empty(allowed);
        await http.PostAsync("/api/v1/auth/support/end", null, Ct);
    }

    [Fact]
    public async Task The_owner_is_told_when_support_enters_and_leaves()
    {
        var (http, _, company) = await SignIn();
        await Auth(http, await Enter(http, company, "Aviso al propietario"));
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        async Task<JsonElement> Notice()
        {
            var list = await owner.GetFromJsonAsync<JsonElement>("/api/v1/profile/pendientes", Ct);
            return list.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("reason").GetString()!.Contains("Aviso al propietario"));
        }
        var entered = await Notice();
        Assert.Equal("Soporte entró a tu espacio", entered.GetProperty("title").GetString());
        await http.PostAsync("/api/v1/auth/support/end", null, Ct);
        var left = await Notice();
        Assert.Equal("Soporte salió de tu espacio", left.GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/v1/profile/pendientes/{left.GetProperty("key").GetString()}/visto", null, Ct)).StatusCode);
        await Assert.ThrowsAsync<InvalidOperationException>(Notice);

        var (technician, _) = await factory.LoginAsync("mvelez@tecnosur.ec");
        Assert.DoesNotContain("\"support\"", await technician.GetStringAsync("/api/v1/profile/pendientes", Ct));
    }

    private static string Pad(string value) => value.Replace('-', '+').Replace('_', '/') + new string('=', (4 - value.Length % 4) % 4);
}
