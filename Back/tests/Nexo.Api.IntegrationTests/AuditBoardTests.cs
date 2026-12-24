using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Npgsql;

namespace Nexo.Api.IntegrationTests;

[Collection(SupportSessionTests.OneAtATime)]
public sealed class AuditBoardTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private const string Root = "/api/plataforma/auditoria";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Registros propios de la prueba: el objeto lleva una marca única para no chocar con las demás.</summary>
    private async Task<string> Seed(int normal, int sensitive, int automatic)
    {
        var mark = "marca" + Guid.NewGuid().ToString("N")[..10];
        await using var connection = new NpgsqlConnection(factory.OwnerConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            insert into audit_logs (id, scope, category, occurred_at, user_name, action, description, object_name, reason, sensitive, automatic, ip_address)
            select gen_random_uuid(), 'Platform', case when n <= @normal then 'Administrative' when n <= @normal + @sensitive then 'DataChange' else 'System' end,
                timestamptz '2026-03-10 15:00:00+00' - n * interval '1 second', 'Persona de prueba', 'company.updated', 'x', @mark, '=1+1',
                n > @normal and n <= @normal + @sensitive, n > @normal + @sensitive, '198.51.100.7'
            from generate_series(1, @normal + @sensitive + @automatic) n
            """, connection);
        command.Parameters.AddWithValue("normal", normal);
        command.Parameters.AddWithValue("sensitive", sensitive);
        command.Parameters.AddWithValue("automatic", automatic);
        command.Parameters.AddWithValue("mark", mark);
        await command.ExecuteNonQueryAsync(Ct);
        return mark;
    }

    [Fact]
    public async Task List_pages_by_fifty_filters_and_counts_by_category()
    {
        var mark = await Seed(normal: 55, sensitive: 3, automatic: 4);
        var (client, _) = await factory.LoginAsync("sofia.ortega@nexogestion.app");
        Task<JsonElement> Get(string query) => client.GetFromJsonAsync<JsonElement>($"{Root}?texto={mark}&{query}", Ct);
        static int Count(JsonElement page) => page.GetProperty("items").GetArrayLength();

        var first = await Get("");
        Assert.Equal(50, Count(first));
        var counts = first.GetProperty("counts");
        Assert.Equal((62, 55, 3, 4, 3, 0), (counts.GetProperty("todas").GetInt32(), counts.GetProperty("altas").GetInt32(), counts.GetProperty("datos").GetInt32(),
            counts.GetProperty("sistema").GetInt32(), counts.GetProperty("sensibles").GetInt32(), counts.GetProperty("soporte").GetInt32()));
        var second = await Get("cursor=" + first.GetProperty("next").GetString());
        Assert.Equal(12, Count(second));
        Assert.Equal(JsonValueKind.Null, second.GetProperty("next").ValueKind);
        var ids = first.GetProperty("items").EnumerateArray().Concat(second.GetProperty("items").EnumerateArray()).Select(i => i.GetProperty("id").GetGuid());
        Assert.Equal(62, ids.Distinct().Count());

        Assert.Equal(3, Count(await Get("sensibles=true")));
        Assert.Equal(3, Count(await Get("categoria=datos")));
        Assert.Equal(58, (await Get("ocultarAutomaticas=true")).GetProperty("counts").GetProperty("todas").GetInt32());
        Assert.Equal(50, Count(await Get("desde=2026-03-10&hasta=2026-03-10")));
        Assert.Equal(0, Count(await Get("desde=2026-03-11")));
        Assert.Equal(50, Count(await Get("persona=Persona%20de%20prueba")));
        Assert.Equal(0, Count(await Get($"empresa={Guid.NewGuid()}")));
        var none = await client.GetFromJsonAsync<JsonElement>($"{Root}?texto=nada-coincide-{Guid.NewGuid():N}", Ct);
        Assert.True(none.GetProperty("anyRecord").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"{Root}?categoria=otra", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"{Root}?cursor=roto", Ct)).StatusCode);
    }

    [Fact]
    public async Task Detail_shows_an_intact_seal_and_export_is_safe_and_recorded()
    {
        var mark = await Seed(1, 1, 0);
        var (client, _) = await factory.LoginAsync("sofia.ortega@nexogestion.app");
        var list = await client.GetFromJsonAsync<JsonElement>($"{Root}?texto={mark}", Ct);
        var detail = await client.GetFromJsonAsync<JsonElement>($"{Root}/{list.GetProperty("items")[0].GetProperty("id").GetGuid()}", Ct);
        Assert.True(detail.GetProperty("seal").GetProperty("intact").GetBoolean());
        Assert.Equal(64, detail.GetProperty("seal").GetProperty("hash").GetString()!.Length);

        var csv = Encoding.UTF8.GetString(await client.GetByteArrayAsync($"{Root}/exportar?texto={mark}&sensibles=true", Ct));
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.Contains("\"'=1+1\"", lines[1]);
        var log = await client.GetFromJsonAsync<JsonElement>($"{Root}?texto=Export%C3%B3%201%20registros", Ct);
        Assert.NotEqual(0, log.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Summary_has_seven_day_series_and_verification_refreshes_integrity()
    {
        var (client, _) = await factory.LoginAsync("sofia.ortega@nexogestion.app");
        await factory.MobileClient().PostAsJsonAsync("/api/v1/auth/login", new { email = "nadie2@ejemplo.test", password = "x" }, Ct);
        foreach (var days in new[] { 1, 7, 30, 90 })
        {
            var summary = await client.GetFromJsonAsync<JsonElement>($"{Root}/resumen?dias={days}", Ct);
            Assert.All(new[] { "actions", "sensitive", "support", "failed" }, k => Assert.Equal(7, summary.GetProperty(k).GetProperty("series").GetArrayLength()));
            if (days > 1) Assert.Equal(days, summary.GetProperty("activity").GetArrayLength());
            var total = summary.GetProperty("actions").GetProperty("value").GetInt32();
            Assert.Equal(total, summary.GetProperty("activity").EnumerateArray().Sum(a => a.GetProperty("normal").GetInt32() + a.GetProperty("sensitive").GetInt32()));
            Assert.Equal(total, summary.GetProperty("categories").EnumerateObject().Sum(c => c.Value.GetInt32()));
            Assert.True(summary.GetProperty("failed").GetProperty("value").GetInt32() > 0);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"{Root}/resumen?dias=12", Ct)).StatusCode);
        var verified = await (await client.PostAsync($"{Root}/verificar", null, Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(verified.GetProperty("intact").GetBoolean(), verified.ToString());
        Assert.True((await client.GetFromJsonAsync<JsonElement>($"{Root}/opciones", Ct)).GetProperty("people").GetArrayLength() > 0);
    }

    [Fact]
    public async Task Only_the_platform_admin_reads_the_audit_and_can_close_an_open_support_session()
    {
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        foreach (var path in new[] { "", "/resumen", "/exportar", "/opciones" })
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync(Root + path, Ct)).StatusCode);

        var (support, _) = await factory.LoginAsync("sofia.ortega@nexogestion.app");
        var company = (await support.GetFromJsonAsync<JsonElement>("/api/v1/platform/companies?search=tecnosur", Ct))[0].GetProperty("id").GetGuid();
        var started = await support.PostAsJsonAsync($"/api/v1/platform/companies/{company}/support-access", new { reason = "Revisión para prueba de cierre" }, Ct);
        Assert.True(started.IsSuccessStatusCode, await started.Content.ReadAsStringAsync(Ct));
        support.DefaultRequestHeaders.Authorization = new("Bearer", (await started.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json, Ct))!.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await support.GetAsync("/api/v1/auth/session", Ct)).StatusCode);

        var (admin, _) = await factory.LoginAsync("sofia.ortega@nexogestion.app");
        var open = (await admin.GetFromJsonAsync<JsonElement>($"{Root}/resumen", Ct)).GetProperty("openSessions").EnumerateArray()
            .Single(s => s.GetProperty("reason").GetString() == "Revisión para prueba de cierre");
        Assert.Equal("abierta", open.GetProperty("state").GetString());
        var close = $"{Root}/soporte/{open.GetProperty("id").GetGuid()}/cerrar";
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync(close, null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync(close, null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await support.GetAsync("/api/v1/auth/session", Ct)).StatusCode);
    }
}
