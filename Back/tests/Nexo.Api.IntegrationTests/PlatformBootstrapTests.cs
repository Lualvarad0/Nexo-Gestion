using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Npgsql;

namespace Nexo.Api.IntegrationTests;

public sealed class PlatformBootstrapTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Production_bootstraps_once_with_or_without_disabled_demos(bool demos)
    {
        var ct = TestContext.Current.CancellationToken;
        var database = "nexo_bootstrap_" + Guid.NewGuid().ToString("N");
        await using (var connection = new NpgsqlConnection(factory.OwnerConnectionString))
        {
            await connection.OpenAsync(ct);
            await using var create = new NpgsqlCommand($"CREATE DATABASE {database}", connection);
            await create.ExecuteNonQueryAsync(ct);
        }
        var connectionString = new NpgsqlConnectionStringBuilder(factory.OwnerConnectionString) { Database = database }.ConnectionString;
        const string email = "cornestonedevelopment@gmail.com";
        var secret = $"Nexo!{Guid.NewGuid():N}8";

        if (demos)
        {
            using var seeded = factory.WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:Nexo", connectionString));
            using var client = seeded.CreateClient();
            client.DefaultRequestHeaders.Add("X-Client-Type", "mobile");
            (await client.PostAsJsonAsync("/api/v1/auth/login",
                new { email = "andres@nexogestion.app", password = NexoApiFactory.SeedPassword }, ct)).EnsureSuccessStatusCode();
        }

        using (var first = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Nexo", connectionString);
            builder.UseSetting("Seed:Enabled", "false");
            builder.UseSetting("Deployment:Public", demos.ToString());
            builder.UseSetting("PlatformBootstrap:Email", email);
            builder.UseSetting("PlatformBootstrap:Enabled", "true");
            builder.UseSetting("PlatformBootstrap:Password", secret);
        }))
        {
            using var client = first.CreateClient();
            client.DefaultRequestHeaders.Add("X-Client-Type", "mobile");
            using var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = secret }, ct);
            response.EnsureSuccessStatusCode();
            var login = await response.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json, ct);
            Assert.True(login!.Session.User.IsPlatformAdmin);
            await using (var audit = new NpgsqlConnection(connectionString))
            {
                await audit.OpenAsync(ct);
                await using var count = new NpgsqlCommand("select count(*) from audit_logs where action = 'admin.bootstrapped' and user_name = 'Script de instalación'", audit);
                Assert.Equal(1L, await count.ExecuteScalarAsync(ct));
            }
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            (await client.GetAsync("/api/v1/platform/dashboard", ct)).EnsureSuccessStatusCode();
        }

        using var reboot = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Nexo", connectionString);
            builder.UseSetting("Seed:Enabled", "false");
            builder.UseSetting("Deployment:Public", demos.ToString());
            builder.UseSetting("PlatformBootstrap:Email", email);
            builder.UseSetting("PlatformBootstrap:Enabled", "true");
            builder.UseSetting("PlatformBootstrap:Password", "irrelevante");
        });
        using var restarted = reboot.CreateClient();
        restarted.DefaultRequestHeaders.Add("X-Client-Type", "mobile");
        (await restarted.PostAsJsonAsync("/api/v1/auth/login", new { email, password = secret }, ct)).EnsureSuccessStatusCode();
    }
}