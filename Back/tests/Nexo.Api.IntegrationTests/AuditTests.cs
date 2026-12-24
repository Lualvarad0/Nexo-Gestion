using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Application.Platform;
using Nexo.Domain.Common;
using Npgsql;

namespace Nexo.Api.IntegrationTests;

public sealed class AuditTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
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

    private static readonly SemaphoreSlim Chain = new(1, 1);

    private async Task Execute(string sql)
    {
        await using var connection = new NpgsqlConnection(factory.OwnerConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private async Task<AuditCheck> Verify()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IAuditIntegrity>().VerifyAsync(Ct);
    }

    [Theory]
    [InlineData("update audit_logs set description = 'otra cosa'")]
    [InlineData("delete from audit_logs")]
    [InlineData("truncate audit_logs")]
    [InlineData("update audit_seals set hash = repeat('a', 64)")]
    [InlineData("delete from audit_seals")]
    [InlineData("truncate audit_seals")]
    public async Task Not_even_the_database_owner_can_change_or_delete_a_record(string sql)
    {
        await factory.LoginAsync("andres@nexogestion.app");
        var error = await Assert.ThrowsAsync<PostgresException>(() => Execute(sql));
        Assert.Contains("inalterable", error.MessageText);
    }

    [Fact]
    public async Task Concurrent_records_stay_in_a_single_chain()
    {
        await Chain.WaitAsync(Ct);
        try
        {
            await Task.WhenAll(Enumerable.Range(0, 24).Select(_ => factory.LoginAsync("andres@nexogestion.app")));
            var check = await Verify();
            Assert.True(check.Intact, check.Problem);
            Assert.Equal(await Scalar<long>("select count(*) from audit_logs"), await Scalar<long>("select count(*) from audit_seals"));
        }
        finally { Chain.Release(); }
    }

    /// <summary>Con los triggers apagados (algo que solo puede hacer quien administra el servidor) la cadena delata el cambio.</summary>
    [Theory]
    [InlineData("update audit_logs set reason = 'inventado' where id = (select audit_id from audit_seals order by seq desc offset 1 limit 1)", "Se modificó")]
    [InlineData("delete from audit_logs where id = (select audit_id from audit_seals order by seq desc offset 1 limit 1)", "Se borró")]
    [InlineData("with s as (delete from audit_seals where seq = (select max(seq) - 1 from audit_seals) returning audit_id) delete from audit_logs where id in (select audit_id from s)", "Falta un registro")]
    [InlineData("with s as (delete from audit_seals where seq > (select max(seq) - 2 from audit_seals) returning audit_id) delete from audit_logs where id in (select audit_id from s)", "Faltan los últimos")]
    public async Task Verification_detects_an_alteration(string tampering, string expected)
    {
        await Chain.WaitAsync(Ct);
        try
        {
            await factory.LoginAsync("andres@nexogestion.app");
            await factory.LoginAsync("andres@nexogestion.app");
            Assert.True((await Verify()).Intact);
            await using var connection = new NpgsqlConnection(factory.OwnerConnectionString);
            await connection.OpenAsync(Ct);
            await using var transaction = await connection.BeginTransactionAsync(Ct);
            // La verificación anterior dejó un registro después del extremo conocido: se adelanta el extremo hasta el final.
            await using (var command = new NpgsqlCommand($"""
                insert into audit_checks (checked_at, user_name, automatic, total, anchor_seq, anchor_hash, head_seq, head_hash, purged)
                    select now(), 'Prueba', true, 0, 0, repeat('0', 64), seq, hash, 0 from audit_seals order by seq desc limit 1;
                set local session_replication_role = replica;
                {tampering};
                """, connection, transaction)) await command.ExecuteNonQueryAsync(Ct);
            await using var verify = new NpgsqlCommand("select problem from audit_verify()", connection, transaction);
            Assert.Contains(expected, (string)(await verify.ExecuteScalarAsync(Ct))!);
            await transaction.RollbackAsync(Ct);
            Assert.True((await Verify()).Intact);
        }
        finally { Chain.Release(); }
    }

    [Fact]
    public async Task Records_older_than_two_years_are_purged_and_the_chain_stays_intact()
    {
        await using var connection = new NpgsqlConnection(factory.OwnerConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using var command = new NpgsqlCommand("""
            set constraints all immediate;
            set local session_replication_role = replica;
            delete from audit_logs; delete from audit_seals; delete from audit_checks;
            set local session_replication_role = origin;
            insert into audit_logs (id, scope, category, occurred_at, user_name, action, description, sensitive, automatic)
                select gen_random_uuid(), 'Platform', 'System', now() - interval '3 years', 'Sistema', 'viejo', 'x', false, true from generate_series(1, 3);
            set local session_replication_role = replica;
            update audit_seals set sealed_at = now() - interval '3 years';
            set local session_replication_role = origin;
            insert into audit_logs (id, scope, category, occurred_at, user_name, action, description, sensitive, automatic)
                values (gen_random_uuid(), 'Platform', 'System', now(), 'Sistema', 'nuevo', 'x', false, true);
            insert into audit_checks (checked_at, user_name, automatic, total, anchor_seq, anchor_hash, head_seq, head_hash, purged)
                select now(), 'Sistema', true, 1, 3, (select hash from audit_seals where seq = 3), 4, hash, 3 from audit_seals where seq = 4;
            delete from audit_logs where action = 'viejo';
            delete from audit_seals where seq <= 3;
            select coalesce(problem, 'intacta') || ' ' || total from audit_verify();
            """, connection, transaction);
        Assert.Equal("intacta 1", await command.ExecuteScalarAsync(Ct));
        await transaction.RollbackAsync(Ct);
    }
}
