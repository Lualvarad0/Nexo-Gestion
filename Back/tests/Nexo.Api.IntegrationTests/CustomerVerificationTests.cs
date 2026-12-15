using System.Net.Http.Json;
using Nexo.Application.Customers;

namespace Nexo.Api.IntegrationTests;

public sealed class CustomerVerificationTests(NexoApiFactory factory)
{
    [Fact]
    public async Task Verification_distinguishes_warnings_and_excludes_current_customer()
    {
        var ct = TestContext.Current.CancellationToken;
        var (client, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        const string route = "/api/clientes/verificar?tipo=";
        var warning = await client.GetFromJsonAsync<CustomerVerification>(route + "Ruc&numero=0992345674001", ct);
        Assert.True(warning!.Valida && warning.Advertencia);
        var invalid = await client.GetFromJsonAsync<CustomerVerification>(route + "Cedula&numero=0912345674", ct);
        Assert.False(invalid!.Valida);
        const string query = route + "Cedula&numero=0923456781";
        var found = await client.GetFromJsonAsync<CustomerVerification>(query, ct);
        var match = Assert.Single(found!.Duplicados);
        var edit = await client.GetFromJsonAsync<CustomerVerification>(query + "&excluir=" + match.Id, ct);
        Assert.Empty(edit!.Duplicados);
    }
}
