using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace Nexo.Api.IntegrationTests;

public sealed class PlatformPanelTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private const string Url = "/api/plataforma/panel";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<T> Scalar<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(factory.OwnerConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(Ct))!;
    }

    [Theory]
    [InlineData("hoy")]
    [InlineData("7d")]
    [InlineData("30d")]
    [InlineData("12m")]
    public async Task Every_range_returns_consistent_blocks(string rango)
    {
        var (client, _) = await factory.LoginAsync("sofia.ortega@nexogestion.app");
        var data = await client.GetFromJsonAsync<JsonElement>($"{Url}?rango={rango}", Ct);
        var panel = data.GetProperty("panel");
        var kpis = panel.GetProperty("kpis");
        foreach (var name in new[] { "companies", "income", "users", "orders", "support" })
            Assert.Equal(10, kpis.GetProperty(name).GetProperty("series").GetArrayLength());
        Assert.Equal(12, panel.GetProperty("income").GetArrayLength());
        Assert.Equal(7, panel.GetProperty("heatmap").GetProperty("cells").GetArrayLength());

        var plans = panel.GetProperty("plans").EnumerateArray().ToList();
        Assert.Equal(kpis.GetProperty("income").GetProperty("value").GetDecimal(), plans.Sum(p => p.GetProperty("income").GetDecimal()));
        Assert.Equal(kpis.GetProperty("companies").GetProperty("value").GetInt32(), plans.Sum(p => p.GetProperty("companies").GetInt32()));

        var funnel = panel.GetProperty("funnel");
        var steps = new[] { "created", "accepted", "firstCustomer", "firstOrder", "weekly" }.Select(s => funnel.GetProperty(s).GetInt32()).ToList();
        Assert.Equal(steps.OrderDescending(), steps);
        Assert.True(data.GetProperty("attention").GetArrayLength() >= 0);
        Assert.True(panel.GetProperty("audit").GetArrayLength() <= 5);
        Assert.Equal(JsonValueKind.Array, data.GetProperty("system").GetProperty("issues").ValueKind);
    }

    [Fact]
    public async Task Numbers_match_the_database_and_leave_test_spaces_out()
    {
        var (client, _) = await factory.LoginAsync("sofia.ortega@nexogestion.app");
        async Task<JsonElement> Panel() => (await client.GetFromJsonAsync<JsonElement>($"{Url}?rango=12m", Ct)).GetProperty("panel");
        static int Kpi(JsonElement panel, string name) => panel.GetProperty("kpis").GetProperty(name).GetProperty("value").GetInt32();

        var before = await Panel();
        Assert.Equal(await Scalar<long>("select count(*) from companies where status = 'Active' and not is_test and not is_deleted"), Kpi(before, "companies"));
        var company = await Scalar<Guid>("select o.company_id from service_orders o join companies c on c.id = o.company_id where c.status = 'Active' group by 1 order by count(*) desc limit 1");
        try
        {
            await Scalar<int>($"with u as (update companies set is_test = true where id = '{company}' returning 1) select count(*)::int from u");
            var after = await Panel();
            Assert.Equal(Kpi(before, "companies") - 1, Kpi(after, "companies"));
            Assert.True(Kpi(after, "orders") < Kpi(before, "orders") || Kpi(before, "orders") == 0);
            Assert.DoesNotContain(after.GetProperty("ranking").EnumerateArray(), r => r.GetProperty("id").GetGuid() == company);
            Assert.DoesNotContain(after.GetProperty("audit").EnumerateArray(), a => a.GetProperty("companyId").ValueKind == JsonValueKind.String && a.GetProperty("companyId").GetGuid() == company);
        }
        finally { await Scalar<int>($"with u as (update companies set is_test = false where id = '{company}' returning 1) select count(*)::int from u"); }
    }

    [Fact]
    public async Task Heatmap_uses_ecuador_time()
    {
        var (client, _) = await factory.LoginAsync("sofia.ortega@nexogestion.app");
        async Task<int> Cell(int day, int hour) => (await client.GetFromJsonAsync<JsonElement>($"{Url}?rango=personalizado&desde=2021-03-01&hasta=2021-03-31", Ct))
            .GetProperty("panel").GetProperty("heatmap").GetProperty("cells")[day][hour].GetInt32();
        Assert.Equal(0, await Cell(0, 22));
        // 03:30 UTC del martes 9 de marzo de 2021 todavía es lunes a las 22:30 en Ecuador.
        await Scalar<int>("""
            with u as (insert into audit_logs (id, scope, category, occurred_at, user_id, user_name, action, description, company_id, automatic)
            select gen_random_uuid(), 'Company', 'DataChange', timestamptz '2021-03-09 03:30:00+00', gen_random_uuid(), 'Persona', 'x', 'x', id, false
            from companies where not is_test limit 1 returning 1) select count(*)::int from u
            """);
        Assert.Equal(1, await Cell(0, 22));
        Assert.Equal(0, await Cell(1, 3));
    }

    [Fact]
    public async Task Only_the_platform_admin_can_read_it_and_ranges_are_validated()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.MobileClient().GetAsync(Url, Ct)).StatusCode);
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync(Url, Ct)).StatusCode);
        var (admin, _) = await factory.LoginAsync("sofia.ortega@nexogestion.app");
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5)).DateTime);
        foreach (var query in new[] { "rango=90d", "rango=personalizado", "rango=personalizado&desde=2019-12-31&hasta=2020-02-01",
            $"rango=personalizado&desde=2026-01-01&hasta={today.AddDays(1):yyyy-MM-dd}", "rango=personalizado&desde=2026-02-02&hasta=2026-02-01" })
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"{Url}?{query}", Ct)).StatusCode);
    }
}
