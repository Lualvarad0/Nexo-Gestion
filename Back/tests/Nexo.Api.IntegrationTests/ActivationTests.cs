using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Application.Common;
using Nexo.Infrastructure.Services;

namespace Nexo.Api.IntegrationTests;

/// <summary>API con el correo capturado: el enlace de invitación solo viaja por ahí, así que es la única forma de obtenerlo.</summary>
public sealed class ActivationHost : IAsyncLifetime, IDisposable
{
    private readonly NexoApiFactory factory;
    private readonly bool _own;

    public ActivationHost() : this(new NexoApiFactory()) => _own = true;

    /// <summary>Usa una API que otro ya inició y que ese otro cierra.</summary>
    internal ActivationHost(NexoApiFactory shared) => factory = shared;

    public ValueTask InitializeAsync() => _own ? factory.InitializeAsync() : ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        Dispose();
        if (_own) await factory.DisposeAsync();
    }

    public const string Password = "Clave-Nueva-2026";

    public CapturedEmail Mail { get; } = new();
    public NexoApiFactory Factory => factory;

    private WebApplicationFactory<Program>? _host;
    public WebApplicationFactory<Program> Host => _host ??= factory.WithWebHostBuilder(Configure);

    public void Configure(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services => services.AddSingleton<IEmailSender>(Mail));

    public HttpClient Client(string? bearer = null)
    {
        var client = Host.CreateClient();
        client.DefaultRequestHeaders.Add("X-Client-Type", "mobile");
        if (bearer is not null) client.DefaultRequestHeaders.Authorization = new("Bearer", bearer);
        return client;
    }

    /// <summary>Esta API firma con su propia clave: se ingresa aquí y no en la compartida.</summary>
    public async Task<HttpClient> LoginAsync(string email, string password = NexoApiFactory.SeedPassword)
    {
        using var client = Client();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password }, TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return Client((await response.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json, TestContext.Current.CancellationToken))!.AccessToken);
    }

    /// <summary>Crea una empresa e invita a su propietario. Devuelve el token que llegó por correo.</summary>
    public async Task<(Guid Company, string Email, string Token)> InviteOwnerAsync(string? message = null)
    {
        var ct = TestContext.Current.CancellationToken;
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"dueno-{suffix}@ejemplo.test";
        using var platform = await LoginAsync("andres@nexogestion.app");
        var created = await platform.PostAsJsonAsync("/api/v1/platform/companies", new
        {
            name = $"Taller {suffix}", legalName = $"Taller {suffix} S.A.", contactName = "Hernán Mendoza Ruiz", contactEmail = email, country = "Ecuador",
            inventoryMode = "OwnLocations", slug = $"ws-taller-{suffix}", plan = "Professional", activity = "TechnicalService",
        }, NexoApiFactory.Json, ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(ct));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        return (id, email, await SendOwnerAsync(id, email, message));
    }

    public async Task<string> SendOwnerAsync(Guid company, string email, string? message = null)
    {
        var ct = TestContext.Current.CancellationToken;
        using var platform = await LoginAsync("andres@nexogestion.app");
        var sent = await platform.PostAsJsonAsync($"/api/v1/platform/companies/{company}/owner-invitation",
            new { fullName = "Hernán Mendoza Ruiz", email, role = "CompanyOwner", message }, NexoApiFactory.Json, ct);
        Assert.True(sent.IsSuccessStatusCode, await sent.Content.ReadAsStringAsync(ct));
        return Mail.Token(email);
    }

    /// <summary>Invita y activa a un propietario. Devuelve su sesión ya iniciada.</summary>
    public async Task<(Guid Company, string Email, HttpClient Session, AuthResponse Auth)> ActivateOwnerAsync()
    {
        var (company, email, token) = await InviteOwnerAsync();
        var auth = await AcceptAsync(token);
        return (company, email, Client(auth.AccessToken), auth);
    }

    /// <summary>Un propietario invita a un técnico, que activa su cuenta.</summary>
    public async Task<HttpClient> ActivateMemberAsync(HttpClient owner)
    {
        var ct = TestContext.Current.CancellationToken;
        var email = $"tecnico-{Guid.NewGuid().ToString("N")[..8]}@ejemplo.test";
        var options = await owner.GetFromJsonAsync<JsonElement>("/api/v1/team/options", ct);
        var branch = options.GetProperty("branches")[0].GetProperty("id").GetGuid();
        var sent = await owner.PostAsJsonAsync("/api/v1/team/invitations",
            new { emails = new[] { email }, role = "Technician", branchIds = new[] { branch } }, NexoApiFactory.Json, ct);
        Assert.True(sent.IsSuccessStatusCode, await sent.Content.ReadAsStringAsync(ct));
        return Client((await AcceptAsync(Mail.Token(email))).AccessToken);
    }

    public async Task<AuthResponse> AcceptAsync(string token)
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = Client();
        var response = await client.PostAsJsonAsync("/api/v1/auth/invitations/accept", new
        {
            token, password = Password, account = new { firstName = "Hernán", lastName = "Mendoza Ruiz", phone = "0998123456", acceptTerms = true },
        }, ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        return (await response.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json, ct))!;
    }

    public void Dispose() => _host?.Dispose();
}

public sealed class CapturedEmail : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _messages = new();

    public IReadOnlyList<EmailMessage> To(string address) => [.. _messages.Where(m => m.To == address)];

    /// <summary>Token del último enlace enviado a esa dirección.</summary>
    public string Token(string address) => Uri.UnescapeDataString(To(address)[^1].ActionUrl!.Split('/')[^1]);

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        _messages.Enqueue(message);
        return Task.CompletedTask;
    }
}

public sealed class ActivationTests(ActivationHost host) : IClassFixture<ActivationHost>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_owner_invitation_shows_who_invites_and_everything_needed_to_activate()
    {
        var (_, email, _) = await host.InviteOwnerAsync("Cualquier duda <escríbenos>.\nGracias.");
        var message = host.Mail.To(email)[^1];
        var html = EmailTemplate.Html(message);
        var text = EmailTemplate.Text(message);

        Assert.Matches("^Te invitaron a Taller .+ en Nexo Gestión$", message.Subject);
        Assert.StartsWith("Hola Hernán, tu espacio de Taller", message.Heading);
        Assert.Contains("/activar/", message.ActionUrl);
        foreach (var expected in new[] { "Cornerstone Develop", "Activar mi cuenta", email, "Profesional · ", "El enlace vence", "(hora de Ecuador)", message.ActionUrl!, "nadie podrá entrar sin el enlace" })
        {
            Assert.Contains(expected, html);
            Assert.Contains(expected, text);
        }
        Assert.Contains("cuenta de Propietario", text);
        Assert.Contains("Cualquier duda &lt;escríbenos&gt;.<br>Gracias.", html);
        Assert.DoesNotContain("<style", html);
        Assert.Equal("soporte@nexogestion.app", EmailTemplate.ToMime(message, new EmailOptions()).ReplyTo.Mailboxes.Single().Address);
    }

    [Fact]
    public async Task The_member_invitation_shows_role_and_branches_and_does_not_greet_with_the_mailbox()
    {
        var email = $"campo-{Guid.NewGuid():N}@ejemplo.test";
        using var owner = await host.LoginAsync("hmendoza@tecnosur.ec");
        var branches = await owner.GetFromJsonAsync<JsonElement>("/api/v1/team/options", Ct);
        var sent = await owner.PostAsJsonAsync("/api/v1/team/invitations",
            new { emails = new[] { email }, role = "Technician", branchIds = new[] { branches.GetProperty("branches")[0].GetProperty("id").GetGuid() } }, Ct);
        Assert.True(sent.IsSuccessStatusCode, await sent.Content.ReadAsStringAsync(Ct));
        var message = host.Mail.To(email)[^1];
        Assert.Contains("te invitó a TecnoSur", message.Subject);
        Assert.Equal("Te sumaron al equipo de TecnoSur", message.Heading);
        Assert.StartsWith("Hola, ", message.Paragraphs[0]);
        Assert.Contains("te dio acceso como Técnico", message.Paragraphs[0]);
        Assert.Equal(["Empresa", "Tu usuario", "Rol", "Sucursal", "El enlace vence"], message.Details.Select(d => d.Label));
    }

    private async Task<(string State, JsonElement Body)> OpenAsync(string token)
    {
        using var client = host.Client();
        var response = await client.PostAsJsonAsync("/api/v1/auth/invitations/open", new { token }, Ct);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return (body.GetProperty("state").GetString()!, body);
    }

    private async Task<int> SqlAsync(FormattableString sql)
    {
        using var scope = host.Host.Services.CreateScope();
        return await ((Nexo.Infrastructure.Persistence.NexoDbContext)scope.ServiceProvider.GetRequiredService<ISystemDbContext>()).Database.ExecuteSqlInterpolatedAsync(sql, Ct);
    }

    private async Task<bool> AttentionAsync(string type, string text)
    {
        using var platform = await host.LoginAsync("andres@nexogestion.app");
        var items = await platform.GetFromJsonAsync<JsonElement>("/api/v1/platform/attention", Ct);
        return items.EnumerateArray().Any(i => i.GetProperty("type").GetString() == type && i.GetProperty("detail").GetString()!.Contains(text, StringComparison.Ordinal));
    }

    private static async Task<bool> EventuallyAsync(Func<Task<bool>> check)
    {
        for (var i = 0; i < 40; i++)
        {
            if (await check()) return true;
            await Task.Delay(100, Ct);
        }
        return false;
    }

    [Fact]
    public async Task Only_a_valid_link_shows_the_invitation()
    {
        var (company, email, token) = await host.InviteOwnerAsync();
        var (state, body) = await OpenAsync(token);
        Assert.Equal("Valid", state);
        var invitation = body.GetProperty("invitation");
        Assert.Equal(("Hernán", "Mendoza Ruiz", email, true), (invitation.GetProperty("firstName").GetString(), invitation.GetProperty("lastName").GetString(),
            invitation.GetProperty("email").GetString(), invitation.GetProperty("isOwner").GetBoolean()));

        var newer = await host.SendOwnerAsync(company, email);
        await SqlAsync($"update invitations set expires_at = now() - interval '1 hour' where company_id = {company} and status = 'Pending'");
        foreach (var (link, expected) in new[] { (token, "Replaced"), (newer, "Expired"), ("inventado", "Invalid") })
        {
            (state, body) = await OpenAsync(link);
            Assert.Equal(expected, state);
            Assert.Equal(JsonValueKind.Null, body.GetProperty("invitation").ValueKind);
            Assert.DoesNotContain(email, body.GetRawText());
        }
    }

    [Fact]
    public async Task Asking_for_a_new_link_answers_the_same_for_everyone_and_reaches_the_superadmin()
    {
        var (company, email, token) = await host.InviteOwnerAsync();
        await SqlAsync($"update companies set is_test = false where id = {company}");
        await SqlAsync($"update invitations set expires_at = now() - interval '1 hour' where company_id = {company}");
        using var client = host.Client();
        async Task<string> Ask(object body)
        {
            var response = await client.PostAsJsonAsync("/api/v1/auth/invitations/request-link", body, Ct);
            return $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}";
        }

        var unknown = await Ask(new { token = "inventado", email = "nadie@ejemplo.test" });
        Assert.Equal(unknown, await Ask(new { token = "inventado", email }));
        Assert.True(await EventuallyAsync(() => AttentionAsync("activation-link", email)));
        Assert.Equal(unknown, await Ask(new { token }));
        Assert.StartsWith("400", await Ask(new { token = "inventado", email = "sin-arroba" }));

        Assert.True(await EventuallyAsync(() => Task.FromResult(host.Mail.To("andres@nexogestion.app").Any(m => m.Paragraphs[0].Contains(email, StringComparison.Ordinal)))));
        await Task.Delay(500, Ct);
        Assert.Single(host.Mail.To("andres@nexogestion.app"), m => m.Paragraphs[0].Contains(email, StringComparison.Ordinal));
        Assert.Empty(host.Mail.To("nadie@ejemplo.test"));

        await host.SendOwnerAsync(company, email);
        Assert.False(await AttentionAsync("activation-link", email));
    }

    [Fact]
    public async Task Link_attempts_are_limited_by_ip()
    {
        using var limited = host.Host.WithWebHostBuilder(b => b.UseSetting("RateLimiting:ActivationPerMinute", "3"));
        using var client = limited.CreateClient();
        List<int> codes = [];
        for (var i = 0; i < 4; i++) codes.Add((int)(await client.PostAsJsonAsync("/api/v1/auth/invitations/open", new { token = "x" + i }, Ct)).StatusCode);
        Assert.Equal([200, 200, 200, 429], codes);
    }

    [Fact]
    public async Task Activating_creates_the_account_with_a_session_and_the_link_stops_working()
    {
        var (company, email, token) = await host.InviteOwnerAsync();
        using var client = host.Client();
        async Task<HttpResponseMessage> Accept(object? account, string password = ActivationHost.Password) =>
            await client.PostAsJsonAsync("/api/v1/auth/invitations/accept", new { token, password, account }, Ct);
        var data = new { firstName = "Hernán", lastName = "Mendoza Ruiz", phone = "09 9812 3456", acceptTerms = true };

        var weak = await Accept(data, "SinSimbolo2026");
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Contains("símbolo", await weak.Content.ReadAsStringAsync(Ct));
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await Accept(null)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await Accept(data with { acceptTerms = false })).StatusCode);

        var accepted = await Accept(data);
        Assert.True(accepted.IsSuccessStatusCode, await accepted.Content.ReadAsStringAsync(Ct));
        var auth = (await accepted.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json, Ct))!;
        Assert.Equal((email, "Hernán Mendoza Ruiz", company), (auth.Session.User.Email, auth.Session.User.FullName, auth.Session.Workspace!.Id));
        Assert.Equal("CompanyOwner", auth.Session.Workspace.Role);
        using var session = host.Client(auth.AccessToken);
        var profile = await session.GetFromJsonAsync<JsonElement>("/api/v1/profile", Ct);
        Assert.Equal("+593998123456", profile.GetProperty("phone").GetString());

        Assert.Equal("Used", (await OpenAsync(token)).State);
        Assert.Equal(System.Net.HttpStatusCode.Conflict, (await Accept(data)).StatusCode);
        using var again = await host.LoginAsync(email, ActivationHost.Password);
    }

    [Fact]
    public async Task Someone_with_an_account_joins_with_the_current_password()
    {
        var (_, email, _, _) = await host.ActivateOwnerAsync();
        var (company, _, _) = await host.InviteOwnerAsync();
        var token = await host.SendOwnerAsync(company, email);
        Assert.True((await OpenAsync(token)).Body.GetProperty("invitation").GetProperty("accountExists").GetBoolean());
        using var client = host.Client();
        var wrong = await client.PostAsJsonAsync("/api/v1/auth/invitations/accept", new { token, password = "Otra-Clave-2026" }, Ct);
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal("Valid", (await OpenAsync(token)).State);
        var joined = await client.PostAsJsonAsync("/api/v1/auth/invitations/accept", new { token, password = ActivationHost.Password }, Ct);
        Assert.Equal(2, (await joined.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json, Ct))!.Session.Workspaces.Count);
    }
}
