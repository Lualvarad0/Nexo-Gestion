using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Application.Common;
using Testcontainers.PostgreSql;


namespace Nexo.Api.IntegrationTests;

/// <summary>
/// API real sobre PostgreSQL 18 en un contenedor, con migraciones (incluida RLS) y los datos de ejemplo.
/// Cada clase de pruebas usa la suya (IClassFixture): así ninguna depende de lo que otra dejó.
/// xunit.runner.json limita cuántas corren a la vez, por la memoria de Docker.
/// </summary>
public sealed class NexoApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string SeedPassword = "Prueba-Nexo-2026";
    public static readonly string AppRolePassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7")
        .WithDatabase("nexo")
        .WithUsername("postgres")
        .WithPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)))
        .Build();

    private readonly MemoryFileStore _files = new();

    public string OwnerConnectionString => _postgres.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        _ = Server; // Arranca la API: migraciones + datos de ejemplo.
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Nexo", OwnerConnectionString);
        builder.UseSetting("Database:AppRolePassword", AppRolePassword);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Seed:Enabled", "true");
        builder.UseSetting("Seed:Password", SeedPassword);
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)));
        builder.UseSetting("Hangfire:Enabled", "false");
        builder.UseSetting("RateLimiting:LoginPerMinute", "1000");
        builder.UseSetting("RateLimiting:ActivationPerMinute", "1000");
        builder.UseSetting("EmailVerification:TrustedDomains", "ejemplo.test");
        // Con NEXO_TEST_S3 (http://localhost:9090, por ejemplo) se prueba contra un servidor compatible con S3 de verdad.
        // El SDK exige AWS_ACCESS_KEY_ID y AWS_SECRET_ACCESS_KEY: ante un simulador vale cualquier texto.
        if (Environment.GetEnvironmentVariable("NEXO_TEST_S3") is { Length: > 0 } s3)
        {
            builder.UseSetting("Files:Bucket", "nexo-pruebas");
            builder.UseSetting("Files:ServiceUrl", s3);
        }
        else builder.ConfigureTestServices(services => services.AddSingleton<IFileStore>(_files));
    }

    public HttpClient MobileClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Client-Type", "mobile");
        return client;
    }

    public async Task<(HttpClient Client, AuthResponse Auth)> LoginAsync(string email, Guid? companyId = null)
    {
        var client = MobileClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = SeedPassword, companyId }, Json);
        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, auth);
    }
}

public sealed record AuthResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string? RefreshToken, SessionInfo Session);

public sealed record SessionInfo(UserInfo User, List<WorkspaceInfo> Workspaces, CurrentWorkspaceInfo? Workspace, List<string> Permissions,
    JsonElement? Support);

public sealed record UserInfo(Guid Id, string FullName, string Email, bool IsPlatformAdmin);

public sealed record WorkspaceInfo(Guid Id, string Name, string Slug, string Role);

public sealed record CurrentWorkspaceInfo(Guid Id, string Name, string Slug, string? Role, decimal CardSurchargePercent);

public sealed record ProductInfo(Guid Id, string Code, string Name, decimal CashPrice, decimal CardPrice, bool CardPriceIsManual);

public sealed record ProductPage(List<ProductInfo> Items, int Total);

public sealed record ProductList(ProductPage Page, List<string> Categories);
