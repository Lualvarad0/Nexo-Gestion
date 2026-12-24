using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Application.Common;
using Nexo.Infrastructure.Persistence;
using Npgsql;

namespace Nexo.Api.IntegrationTests;

public sealed class TenantIsolationTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private async Task<(Guid TecnoSur, Guid Climatec)> CompanyIdsAsync()
    {
        await using var connection = new NpgsqlConnection(factory.OwnerConnectionString);
        await connection.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand("select slug, id from companies where slug in ('ws-tecnosur','ws-climatec')", connection);
        await using var reader = await cmd.ExecuteReaderAsync(Ct);
        var ids = new Dictionary<string, Guid>();
        while (await reader.ReadAsync(Ct)) ids[reader.GetString(0)] = reader.GetGuid(1);
        return (ids["ws-tecnosur"], ids["ws-climatec"]);
    }

    [Fact]
    public async Task Rls_blocks_other_company_rows_even_without_ef_filters()
    {
        var (tecnosur, climatec) = await CompanyIdsAsync();
        var appConnection = DatabaseOptions.AppConnectionString(factory.OwnerConnectionString, NexoApiFactory.AppRolePassword);

        await using var connection = new NpgsqlConnection(appConnection);
        await connection.OpenAsync(Ct);
        await using (var set = new NpgsqlCommand("select set_config('app.company_id', @c, false)", connection))
        {
            set.Parameters.AddWithValue("c", tecnosur.ToString());
            await set.ExecuteScalarAsync(Ct);
        }

        // SQL directo, sin EF ni filtros: la base solo devuelve filas de TecnoSur.
        await using var other = new NpgsqlCommand("select count(*) from products where company_id = @c", connection);
        other.Parameters.AddWithValue("c", climatec);
        Assert.Equal(0L, (long)(await other.ExecuteScalarAsync(Ct))!);

        await using var all = new NpgsqlCommand("select count(distinct company_id) from products", connection);
        Assert.Equal(1L, (long)(await all.ExecuteScalarAsync(Ct))!);

        // Tampoco se puede insertar una fila a nombre de otra empresa.
        await using var insert = new NpgsqlCommand(
            "insert into customers (id, company_id, name, id_number, person_type, created_at, is_deleted) " +
            "values (gen_random_uuid(), @c, 'Intruso', '0999999999', 'Natural', now(), false)", connection);
        insert.Parameters.AddWithValue("c", climatec);
        var error = await Assert.ThrowsAsync<PostgresException>(() => insert.ExecuteNonQueryAsync(Ct));
        Assert.Equal("42501", error.SqlState);
    }

    [Fact]
    public async Task Rls_returns_nothing_when_no_company_is_set()
    {
        var appConnection = DatabaseOptions.AppConnectionString(factory.OwnerConnectionString, NexoApiFactory.AppRolePassword);
        await using var connection = new NpgsqlConnection(appConnection);
        await connection.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand("select count(*) from products", connection);
        Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync(Ct))!);
    }

    [Fact]
    public async Task App_role_cannot_read_accounts_or_sessions()
    {
        var appConnection = DatabaseOptions.AppConnectionString(factory.OwnerConnectionString, NexoApiFactory.AppRolePassword);
        await using var connection = new NpgsqlConnection(appConnection);
        await connection.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand("select count(*) from users", connection);
        var error = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteScalarAsync(Ct));
        Assert.Equal("42501", error.SqlState);
    }

    [Fact]
    public async Task Ef_context_ignoring_filters_still_isolated_by_rls()
    {
        var (tecnosur, climatec) = await CompanyIdsAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var options = new DbContextOptionsBuilder<NexoDbContext>()
            .UseNpgsql(DatabaseOptions.AppConnectionString(factory.OwnerConnectionString, NexoApiFactory.AppRolePassword))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(new TenantConnectionInterceptor(new FixedTenant(tecnosur)))
            .Options;
        await using var db = new NexoDbContext(options, new FixedTenant(tecnosur));

        var leaked = await db.Products.IgnoreQueryFilters().CountAsync(p => p.CompanyId == climatec, Ct);
        Assert.Equal(0, leaked);
        Assert.True(await db.Products.IgnoreQueryFilters().AnyAsync(Ct));
    }

    [Fact]
    public async Task Manager_creates_product_in_tecnosur_and_does_not_see_it_in_climatec()
    {
        var (client, auth) = await factory.LoginAsync("carla.mendoza@tecnosur.ec");
        Assert.Equal("ws-tecnosur", auth.Session.Workspace!.Slug);

        var create = await client.PostAsJsonAsync("/api/v1/catalog/products", new
        {
            code = "AISL-001", name = "Producto solo de TecnoSur", category = "Accesorios", supplier = "Tecnomega",
            cost = 10m, cashPrice = 20m, cardPrice = (decimal?)null, tracksSerial = false, minStock = 1,
        }, NexoApiFactory.Json, Ct);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var climatec = auth.Session.Workspaces.Single(w => w.Slug == "ws-climatec");
        var switched = await client.PostAsJsonAsync("/api/v1/auth/switch-company", new { companyId = climatec.Id }, NexoApiFactory.Json, Ct);
        switched.EnsureSuccessStatusCode();
        var newAuth = (await switched.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json, Ct))!;
        Assert.Equal("Supervisor", newAuth.Session.Workspace!.Role);

        // El token anterior (TecnoSur) deja de servir: la sesión ahora apunta a Climatec.
        var stale = await client.GetAsync("/api/v1/catalog/products", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);

        client.DefaultRequestHeaders.Authorization = new("Bearer", newAuth.AccessToken);
        var list = await client.GetFromJsonAsync<ProductList>("/api/v1/catalog/products?search=AISL&pageSize=100", NexoApiFactory.Json, Ct);
        Assert.Equal(0, list!.Page.Total);
        var all = await client.GetFromJsonAsync<ProductList>("/api/v1/catalog/products?pageSize=100", NexoApiFactory.Json, Ct);
        Assert.Equal(10, all!.Page.Total);
        Assert.Contains("Aires acondicionados", all.Categories);
    }

    private sealed class FixedTenant(Guid companyId) : ITenantContext
    {
        public Guid? CompanyId => companyId;
    }
}
