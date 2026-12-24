using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;

namespace Nexo.Api.IntegrationTests;

/// <summary>CP10: el aviso de descarga usa un token de un solo uso que solo existe en claro en el servidor y en la PC.</summary>
public sealed class BackupNoticeTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Igual que <c>nexo.sh autorizar-aviso</c>.</summary>
    private async Task<string> AuthorizeAsync(string file, string lifetime = "6 hours")
    {
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        await ExecuteAsync("insert into backup_downloads (id, token_hash, file_name, created_at, expires_at) values (gen_random_uuid(), @hash, @file, now(), now() + @life::interval)",
            ("hash", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)))), ("file", file), ("life", lifetime));
        return token;
    }

    private async Task<object?> ExecuteAsync(string sql, params (string Name, object Value)[] values)
    {
        await using var connection = new NpgsqlConnection(factory.OwnerConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value);
        return await command.ExecuteScalarAsync(Ct);
    }

    private static Task<HttpResponseMessage> NotifyAsync(HttpClient client, string? token) =>
        client.PostAsJsonAsync("/api/v1/backups/downloaded", new { token }, Ct);

    [Fact]
    public async Task The_token_works_once_and_the_download_is_shown_and_audited()
    {
        var file = $"nexo-completo-{Guid.NewGuid():N}.tar.gz";
        var token = await AuthorizeAsync(file);
        using var anonymous = factory.CreateClient();

        // Dos avisos a la vez: solo uno puede usar el token.
        var answers = await Task.WhenAll(NotifyAsync(anonymous, token), NotifyAsync(anonymous, token));
        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.NotFound], answers.Select(a => a.StatusCode).Order());
        Assert.Equal(HttpStatusCode.NotFound, (await NotifyAsync(anonymous, token)).StatusCode);

        var (admin, _) = await factory.LoginAsync("andres@nexogestion.app");
        var state = await admin.GetFromJsonAsync<JsonElement>("/api/v1/platform/settings/backups", Ct);
        Assert.Equal(file, state.GetProperty("download").GetProperty("file").GetString());
        Assert.False(state.GetProperty("overdue").GetBoolean());
        Assert.Equal(1L, await ExecuteAsync("select count(*) from audit_logs where action = 'backup.downloaded' and object_name = @o", ("o", $"respaldo {file}")));
        Assert.Equal(0L, await ExecuteAsync("select count(*) from audit_logs where description like @t or changes::text like @t", ("t", $"%{token}%")));
    }

    [Fact]
    public async Task Unknown_expired_and_malformed_tokens_get_the_same_answer()
    {
        using var anonymous = factory.CreateClient();
        var expired = await AuthorizeAsync("nexo-vencido.tar.gz", "-1 minutes");
        foreach (var token in new[] { expired, new string('a', 64), "corto", null })
        {
            var response = await NotifyAsync(anonymous, token);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("backup.token_invalid", (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task Only_the_platform_sees_the_backup_state()
    {
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/v1/platform/settings/backups", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/v1/platform/settings/backups", Ct)).StatusCode);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(6, false)]
    [InlineData(8, true)]
    public void More_than_seven_days_without_a_download_is_overdue(int? days, bool overdue)
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(overdue, Domain.Platform.BackupDownload.Overdue(days is { } d ? now.AddDays(-d) : null, now));
    }
}
