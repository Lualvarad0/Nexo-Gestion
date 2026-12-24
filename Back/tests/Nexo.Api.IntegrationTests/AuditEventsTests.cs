using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace Nexo.Api.IntegrationTests;

public sealed class AuditEventsTests(NexoApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Row(string Action, string? Object, string? Reason, string Result, string? Changes, bool Sensitive, bool Automatic, string? Device, Guid? Group);

    private async Task<List<Row>> Rows(string where, params (string Name, object Value)[] args)
    {
        await using var connection = new NpgsqlConnection(factory.OwnerConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            $"select action, object_name, reason, result, changes::text, sensitive, automatic, device, group_id from audit_logs where {where} order by occurred_at", connection);
        foreach (var (name, value) in args) command.Parameters.AddWithValue(name, value);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var rows = new List<Row>();
        while (await reader.ReadAsync(Ct))
            rows.Add(new Row(reader.GetString(0), reader[1] as string, reader[2] as string, reader.GetString(3), reader[4] as string,
                reader.GetBoolean(5), reader.GetBoolean(6), reader[7] as string, reader[8] as Guid?));
        return rows;
    }

    private HttpClient From(string ip, string? agent = null)
    {
        var client = factory.MobileClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", ip);
        if (agent is not null) client.DefaultRequestHeaders.UserAgent.ParseAdd(agent);
        return client;
    }

    [Fact]
    public async Task Consecutive_failures_from_one_ip_share_a_group_and_a_success_starts_another()
    {
        const string ip = "203.0.113.41";
        using var client = From(ip);
        Task<HttpResponseMessage> Try(string email, string password) => client.PostAsJsonAsync("/api/v1/auth/login", new { email, password }, Ct);
        for (var i = 0; i < 3; i++) await Try("nadie@ejemplo.test", "equivocada");
        (await Try("sfranco@tecnosur.ec", NexoApiFactory.SeedPassword)).EnsureSuccessStatusCode();
        await Try("nadie@ejemplo.test", "equivocada");

        var failed = await Rows("action = 'login.failed' and ip_address = @ip", ("ip", ip));
        Assert.Equal(4, failed.Count);
        Assert.Single(failed.Take(3).Select(r => r.Group).Distinct());
        Assert.NotEqual(failed[0].Group, failed[3].Group);
        Assert.All(failed, r => Assert.True(r.Sensitive && r.Object == "nadie@ejemplo.test" && r.Result == "Rechazado"));
    }

    [Fact]
    public async Task Too_many_attempts_record_the_blocked_account()
    {
        using var client = From("203.0.113.42");
        for (var i = 0; i < 7; i++)
            await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "eguaman@climatec.ec", password = "equivocada" }, Ct);
        var blocked = Assert.Single(await Rows("action = 'login.blocked' and object_name = 'eguaman@climatec.ec'"));
        Assert.Equal("Bloqueada 15 min", blocked.Result);
        Assert.True(blocked.Sensitive);
    }

    [Fact]
    public async Task A_new_device_is_recorded_once_and_never_on_the_first_sign_in()
    {
        const string windows = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
        const string phone = "Mozilla/5.0 (Linux; Android 15) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36";
        foreach (var agent in new[] { windows, windows, phone, phone })
        {
            using var client = From("203.0.113.43", agent);
            (await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "ploor@tecnosur.ec", password = NexoApiFactory.SeedPassword }, Ct)).EnsureSuccessStatusCode();
        }
        var device = Assert.Single(await Rows("action = 'device.new' and ip_address = '203.0.113.43'"));
        Assert.Equal("Chrome en Android", device.Object);
        Assert.Equal("Chrome 131 · Android", device.Device);
    }

    [Fact]
    public async Task Company_life_cycle_records_reason_before_and_after()
    {
        var (client, _) = await factory.LoginAsync("sofia.ortega@nexogestion.app");
        var slug = $"ws-aud-{Guid.NewGuid():N}"[..20];
        var body = new { name = "Auditada", legalName = "Auditada S.A.", slug, contactName = "Ana Paz", contactEmail = "ana@ejemplo.test", country = "Ecuador", plan = "Basic", inventoryMode = "OwnLocations" };
        var created = await client.PostAsJsonAsync("/api/v1/platform/companies", body, Ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(Ct));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        async Task<HttpStatusCode> Send(string path, object? input) => (await client.PostAsJsonAsync($"/api/v1/platform/companies/{id}/{path}", input, Ct)).StatusCode;

        (await client.PutAsJsonAsync($"/api/v1/platform/companies/{id}", new { body.name, body.legalName, body.contactEmail, body.country, plan = "Enterprise", planReason = "Creció su equipo" }, Ct)).EnsureSuccessStatusCode();
        await Send("activate", null);
        Assert.Equal(HttpStatusCode.BadRequest, await Send("suspend", new { reason = " " }));
        Assert.True((int)await Send("suspend", new { reason = "Pago vencido" }) < 300);
        Assert.Equal(HttpStatusCode.BadRequest, await Send("reactivate", new { note = (string?)null }));
        Assert.True((int)await Send("reactivate", new { note = "Regularizó el pago" }) < 300);

        var rows = await Rows("company_id = @id and scope = 'Platform'", ("id", id));
        Assert.Equal(["company.created", "company.plan_changed", "company.activated", "company.suspended", "company.reactivated"], rows.Select(r => r.Action));
        Assert.All(rows, r => Assert.Equal("Auditada", r.Object));
        Assert.Contains("\"after\": \"Empresarial\"", rows[1].Changes);
        Assert.Contains("\"before\": \"Básico\"", rows[1].Changes);
        Assert.Equal("Creció su equipo", rows[1].Reason);
        Assert.Equal("Pago vencido", rows[3].Reason);
        Assert.Equal("Regularizó el pago", rows[4].Reason);
        Assert.All(rows.Skip(3).Append(rows[1]), r => Assert.True(r.Sensitive));
    }

    [Fact]
    public async Task Support_can_be_extended_with_a_reason_and_signing_out_closes_it()
    {
        var (client, _) = await factory.LoginAsync("sofia.ortega@nexogestion.app");
        var companies = await client.GetFromJsonAsync<JsonElement>("/api/v1/platform/companies?search=megaredes", Ct);
        if (companies.GetArrayLength() == 0) companies = await client.GetFromJsonAsync<JsonElement>("/api/v1/platform/companies?search=tecnosur", Ct);
        var company = companies[0].GetProperty("id").GetGuid();
        var started = await client.PostAsJsonAsync($"/api/v1/platform/companies/{company}/support-access", new { reason = "Revisión para prueba de ampliación", durationMinutes = 30 }, Ct);
        started.EnsureSuccessStatusCode();
        var support = (await started.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json, Ct))!;
        client.DefaultRequestHeaders.Authorization = new("Bearer", support.AccessToken);
        var grant = support.Session.Support!.Value.GetProperty("grantId").GetGuid();
        var expires = support.Session.Support!.Value.GetProperty("expiresAt").GetDateTimeOffset();

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/support/extend", new { reason = "", durationMinutes = 60 }, Ct)).StatusCode);
        var extended = await client.PostAsJsonAsync("/api/v1/auth/support/extend", new { reason = "Falta revisar la caja", durationMinutes = 60 }, Ct);
        extended.EnsureSuccessStatusCode();
        var renewed = (await extended.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json, Ct))!;
        Assert.Equal(expires.AddHours(1), renewed.Session.Support!.Value.GetProperty("expiresAt").GetDateTimeOffset());
        client.DefaultRequestHeaders.Authorization = new("Bearer", renewed.AccessToken);
        // 30 min + 1 h + 2 h caben en el máximo de cuatro horas; una hora más, no.
        async Task<HttpStatusCode> Extend(int minutes) =>
            (await client.PostAsJsonAsync("/api/v1/auth/support/extend", new { reason = "Sigue la revisión", durationMinutes = minutes }, Ct)).StatusCode;
        Assert.Equal(HttpStatusCode.OK, await Extend(120));
        Assert.Equal(HttpStatusCode.Conflict, await Extend(60));
        await client.PostAsync("/api/v1/auth/logout", null, Ct);

        var rows = await Rows("entity_id = @id", ("id", grant.ToString()));
        Assert.Equal("support.started", rows[0].Action);
        Assert.Equal("support.ended", rows[^1].Action);
        Assert.Equal("Falta revisar la caja", rows[1].Reason);
        Assert.All(rows, r => Assert.True(r.Sensitive));
    }
}
