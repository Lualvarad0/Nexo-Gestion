using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace Nexo.Api.IntegrationTests;

public sealed class AuditTests(NexoApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<T> Scalar<T>(string sql, params (string Name, object Value)[] args)
    {
        await using var connection = new NpgsqlConnection(factory.OwnerConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in args) command.Parameters.AddWithValue(name, value);
        return (T)(await command.ExecuteScalarAsync(Ct))!;
    }

    [Fact]
    public async Task Sign_in_attempts_are_recorded_without_the_password()
    {
        const string typed = "NoDebeQuedar-Guardada-91";
        var email = $"nadie-{Guid.NewGuid():N}@ejemplo.test";
        var ok = await Scalar<long>("select count(*) from audit_logs where action = 'login.succeeded'");
        using var client = factory.MobileClient();
        var failed = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = typed }, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        // La contraseña escrita por error en el campo del correo tampoco se guarda.
        await client.PostAsJsonAsync("/api/v1/auth/login", new { email = typed, password = typed }, Ct);
        await factory.LoginAsync("andres@nexogestion.app");

        Assert.Equal(1, await Scalar<long>("select count(*) from audit_logs where action = 'login.failed' and scope = 'Platform' and audit_logs::text like '%' || @email || '%'", ("email", email)));
        Assert.True(await Scalar<long>("select count(*) from audit_logs where action = 'login.succeeded'") > ok);
        Assert.Equal(0, await Scalar<long>("select count(*) from audit_logs where lower(audit_logs::text) like '%' || lower(@typed) || '%'", ("typed", typed)));
    }

    [Fact]
    public async Task Settings_changed_by_the_owner_are_recorded_with_before_and_after()
    {
        var (client, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var current = await client.GetFromJsonAsync<JsonElement>("/api/v1/settings/configuration", Ct);
        var identity = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(current.GetProperty("identity"))!;
        identity["phone"] = JsonSerializer.SerializeToElement("0991112233");
        var response = await client.PutAsJsonAsync("/api/v1/settings/configuration",
            new { rowVersion = current.GetProperty("rowVersion").GetUInt32(), identity }, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        var changes = await Scalar<string>("select changes::text from audit_logs where action = 'company.settings_updated' and scope = 'Platform' order by occurred_at desc limit 1");
        Assert.Contains("0991112233", changes);
    }
}
