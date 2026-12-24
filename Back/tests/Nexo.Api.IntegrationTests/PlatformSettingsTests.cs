using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Services;
using Npgsql;

namespace Nexo.Api.IntegrationTests;

/// <summary>Base y API propias: estas reglas valen para toda la plataforma y alterarían las demás pruebas.</summary>
public sealed class SettingsHost : IAsyncLifetime
{
    public const string Admin = "andres@nexogestion.app";
    public const string Address = "190.152.14.7";
    private readonly NexoApiFactory _factory = new();
    private ActivationHost? _host;

    public ActivationHost Host => _host!;
    public IServiceProvider Services => Host.Host.Services;

    public async ValueTask InitializeAsync()
    {
        await _factory.InitializeAsync();
        _host = new(_factory);
    }

    public async ValueTask DisposeAsync()
    {
        _host?.Dispose();
        await _factory.DisposeAsync();
    }

    public async Task<HttpClient> LoginAsync(string email = Admin, string address = Address)
    {
        using var client = Client(null, address);
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = NexoApiFactory.SeedPassword });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return Client((await response.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json))!.AccessToken, address);
    }

    public HttpClient Client(string? bearer, string address)
    {
        var client = Host.Client(bearer);
        client.DefaultRequestHeaders.Add("X-Forwarded-For", address);
        return client;
    }

    public static async Task<HttpResponseMessage> SaveAsync(HttpClient client, string section, Action<JsonObject> change, string? secret = null, string? password = NexoApiFactory.SeedPassword)
    {
        var current = (await client.GetFromJsonAsync<JsonObject>($"/api/v1/platform/settings/values/{section}"))!;
        var data = current["data"]!.AsObject();
        change(data);
        return await client.PutAsJsonAsync($"/api/v1/platform/settings/values/{section}", new { version = (int)current["version"]!, data, secret, password });
    }

    public async Task<object?> SqlAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_factory.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        var value = await command.ExecuteScalarAsync();
        Services.GetRequiredService<IPlatformSettings>().Reload();
        return value;
    }
}

public sealed class PlatformSettingsTests(SettingsHost host) : IClassFixture<SettingsHost>
{
    private const string Root = "/api/v1/platform/settings";
    private const string Secret = "xsmtpsib-Clave-De-Prueba-9f3a";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonElement> ErrorsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors");
    }

    [Fact]
    public async Task Only_the_superadministrator_enters()
    {
        using var anonymous = host.Client(null, SettingsHost.Address);
        using var owner = await host.LoginAsync("hmendoza@tecnosur.ec");
        foreach (var path in new[] { "values/general", "values/mail", "notices", "server", "domain", "database", "versions", "retention", "mail", "integrations" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"{Root}/{path}", Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync($"{Root}/{path}", Ct)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PutAsJsonAsync($"{Root}/values/general", new { version = 0, data = new { }, password = NexoApiFactory.SeedPassword }, Ct)).StatusCode);
    }

    [Fact]
    public async Task Saving_asks_for_the_password_and_audits_before_and_after()
    {
        using var admin = await host.LoginAsync();
        foreach (var password in new[] { null, "", "otra-Clave-123" })
            Assert.True((await ErrorsAsync(await SettingsHost.SaveAsync(admin, "general", d => d["name"] = "Otro nombre", password: password))).TryGetProperty("password", out _));
        Assert.Equal("Nexo Gestión", (string?)(await admin.GetFromJsonAsync<JsonObject>($"{Root}/values/general", Ct))!["data"]!["name"]);

        var saved = await SettingsHost.SaveAsync(admin, "general", d => { d["name"] = "Nexo Prueba"; d["supportWhatsApp"] = "099 123 4567"; d["timeZone"] = "Pacific/Galapagos"; });
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
        Assert.Equal("+593991234567", (string?)(await saved.Content.ReadFromJsonAsync<JsonObject>(Ct))!["data"]!["supportWhatsApp"]);
        var changes = (string)(await host.SqlAsync("select changes::text from audit_logs where action = 'settings.saved' and object_name = 'General' order by occurred_at desc limit 1"))!;
        Assert.Contains("Nexo Gestión", changes);
        Assert.Contains("Nexo Prueba", changes);

        // La versión ya cambió: guardar con la anterior no pisa lo que otra persona guardó.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"{Root}/values/general",
            new { version = 0, data = new { name = "Tarde", supportEmail = "a@ejemplo.test", timeZone = "America/Guayaquil", currency = "USD" }, password = NexoApiFactory.SeedPassword }, Ct)).StatusCode);

        var (company, _, _) = await host.Host.InviteOwnerAsync();
        Assert.Equal("Pacific/Galapagos", await host.SqlAsync($"select time_zone from companies where id = '{company}'"));
        var brand = await host.Client(null, SettingsHost.Address).GetFromJsonAsync<JsonElement>("/api/v1/public/brand", Ct);
        Assert.Equal("Nexo Prueba", brand.GetProperty("name").GetString());
    }

    [Fact]
    public async Task The_mail_key_is_encrypted_and_never_leaves_whole()
    {
        using var admin = await host.LoginAsync();
        static void Brevo(JsonObject d)
        {
            d["provider"] = "brevo"; d["host"] = "smtp-relay.brevo.com"; d["port"] = 587; d["security"] = "StartTls"; d["userName"] = "cuenta@ejemplo.test";
            d["fromName"] = "Nexo"; d["fromAddress"] = "avisos@ejemplo.test"; d["replyTo"] = "soporte@ejemplo.test";
        }
        Assert.True((await ErrorsAsync(await SettingsHost.SaveAsync(admin, "mail", Brevo))).TryGetProperty("secret", out _));

        var saved = await SettingsHost.SaveAsync(admin, "mail", Brevo, Secret);
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
        var bodies = await saved.Content.ReadAsStringAsync(Ct) + await admin.GetStringAsync($"{Root}/values/mail", Ct) + await admin.GetStringAsync($"{Root}/mail", Ct);
        Assert.DoesNotContain(Secret, bodies);
        Assert.Contains("••••9f3a", JsonNode.Parse(await admin.GetStringAsync($"{Root}/values/mail", Ct))!["secretHint"]!.ToString());
        Assert.DoesNotContain("Clave-De-Prueba", (string)(await host.SqlAsync("select secret || data::text from platform_sections where section = 'mail'"))!);
        Assert.Equal(0L, await host.SqlAsync("select count(*) from audit_logs where description || coalesce(changes::text, '') like '%Clave-De-Prueba%' or changes::text like '%9f3a%'"));

        // El envío sí la usa.
        var server = host.Services.GetRequiredService<MailServer>();
        Assert.Equal((Secret, "smtp-relay.brevo.com", "soporte@ejemplo.test"), (server.Current.Password, server.Current.Host, server.ReplyTo));

        // Cambiar el remitente conserva la clave; cambiar el servidor obliga a escribirla otra vez.
        Assert.True((await SettingsHost.SaveAsync(admin, "mail", d => d["fromName"] = "Nexo Dos")).IsSuccessStatusCode);
        Assert.Equal(Secret, server.Current.Password);
        Assert.True((await ErrorsAsync(await SettingsHost.SaveAsync(admin, "mail", d => d["host"] = "smtp.otro.test"))).TryGetProperty("secret", out _));
        var data = JsonNode.Parse(await admin.GetStringAsync($"{Root}/values/mail", Ct))!["data"]!;
        data["host"] = "smtp.otro.test";
        Assert.True((await ErrorsAsync(await admin.PostAsJsonAsync($"{Root}/mail/connection", new { data }, Ct))).TryGetProperty("secret", out _));

        // Volver al servidor deja otra vez EMAIL_*.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"{Root}/values/mail/reset", new { password = "mala" }, Ct)).StatusCode);
        Assert.True((await admin.PostAsJsonAsync($"{Root}/values/mail/reset", new { password = NexoApiFactory.SeedPassword }, Ct)).IsSuccessStatusCode);
        Assert.False(server.IsFromSettings);
        Assert.Equal(server.Environment.Host, server.Current.Host);
        Assert.Equal(0L, await host.SqlAsync("select count(*) from platform_sections where section = 'mail'"));
    }

    [Fact]
    public async Task Networks_never_lock_out_whoever_saves_them()
    {
        using var admin = await host.LoginAsync();
        Assert.True((await ErrorsAsync(await SettingsHost.SaveAsync(admin, "security", d => d["networks"] = new JsonArray("10.0.0.0/8")))).TryGetProperty("networks", out var text));
        Assert.Contains(SettingsHost.Address, text[0].GetString());
        await ErrorsAsync(await SettingsHost.SaveAsync(admin, "security", d => d["networks"] = new JsonArray("no-es-ip")));
        try
        {
            var saved = await SettingsHost.SaveAsync(admin, "security", d => { d["networks"] = new JsonArray("190.152.14.9/24"); d["twoFactorFrom"] = DateTime.UtcNow.AddDays(60).ToString("yyyy-MM-dd"); });
            Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
            Assert.Equal("190.152.14.0/24", (string?)(await saved.Content.ReadFromJsonAsync<JsonObject>(Ct))!["data"]!["networks"]![0]);
            Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"{Root}/values/security", Ct)).StatusCode);

            // Desde otra red no se entra ni sirve una sesión ya abierta. Las empresas no se ven afectadas.
            using var outside = host.Client(admin.DefaultRequestHeaders.Authorization!.Parameter, "8.8.8.8");
            Assert.Equal(HttpStatusCode.Forbidden, (await outside.GetAsync($"{Root}/values/security", Ct)).StatusCode);
            using var login = host.Client(null, "8.8.8.8");
            Assert.Equal(HttpStatusCode.Forbidden, (await login.PostAsJsonAsync("/api/v1/auth/login", new { email = SettingsHost.Admin, password = NexoApiFactory.SeedPassword }, Ct)).StatusCode);
            using var owner = await host.LoginAsync("hmendoza@tecnosur.ec", "8.8.8.8");
            Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/v1/auth/session", Ct)).StatusCode);

            // Acciones críticas: la contraseña del ingreso vale 15 minutos; después se pide otra vez.
            var company = (await admin.GetFromJsonAsync<JsonElement>("/api/v1/platform/companies?search=climatec", Ct))[0].GetProperty("id").GetGuid();
            await host.SqlAsync("update user_sessions set password_confirmed_at = now() - interval '16 minutes'");
            var blocked = await admin.PostAsJsonAsync($"/api/v1/platform/companies/{company}/suspend", new { reason = "Prueba" }, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
            Assert.Equal("password", blocked.Headers.GetValues("X-Nexo-Confirm").Single());
            Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/plataforma/auditoria/exportar", Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/v1/auth/confirm-password", new { password = "mala" }, Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync("/api/v1/auth/confirm-password", new { password = NexoApiFactory.SeedPassword }, Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/plataforma/auditoria/exportar", Ct)).StatusCode);

            // Dos pasos vencido: solo queda Mi perfil y la sesión, para poder activarlo.
            await host.SqlAsync("update platform_sections set data = jsonb_set(data, '{twoFactorFrom}', '\"2026-01-01\"') where section = 'security'");
            var required = await admin.GetAsync($"{Root}/values/general", Ct);
            Assert.Equal("auth.two_factor_required", (await required.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
            var session = await admin.GetFromJsonAsync<JsonElement>("/api/v1/auth/session", Ct);
            Assert.True(session.GetProperty("rules").GetProperty("mustEnableTwoFactor").GetBoolean());
            Assert.Equal(30, session.GetProperty("rules").GetProperty("idleMinutes").GetInt32());
            Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/auth/2fa/setup", Ct)).StatusCode);
        }
        finally { await host.SqlAsync("delete from platform_sections where section = 'security'"); }
    }

    [Fact]
    public async Task Support_settings_and_read_only_are_applied_by_the_server()
    {
        using var admin = await host.LoginAsync("sofia.ortega@nexogestion.app");
        var saved = await SettingsHost.SaveAsync(admin, "support", d => { d["defaultMinutes"] = 120; d["maximumHours"] = 2; d["notifyOwner"] = false; d["reasons"] = new JsonArray("Revisar caja", " revisar caja ", ""); });
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
        Assert.Single((await saved.Content.ReadFromJsonAsync<JsonObject>(Ct))!["data"]!["reasons"]!.AsArray());
        var company = (await admin.GetFromJsonAsync<JsonElement>("/api/v1/platform/companies?search=tecnosur", Ct))[0].GetProperty("id").GetGuid();
        var mails = host.Host.Mail.To("hmendoza@tecnosur.ec").Count;
        var started = await admin.PostAsJsonAsync($"/api/v1/platform/companies/{company}/support-access", new { reason = "Revisar caja" }, Ct);
        var support = (await started.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json, Ct))!;
        var info = support.Session.Support!.Value;
        Assert.True(info.GetProperty("readOnly").GetBoolean());
        Assert.InRange((info.GetProperty("expiresAt").GetDateTimeOffset() - DateTimeOffset.UtcNow).TotalMinutes, 115, 121);
        Assert.Equal(mails, host.Host.Mail.To("hmendoza@tecnosur.ec").Count);
        using var inside = host.Client(support.AccessToken, SettingsHost.Address);
        var extended = await inside.PostAsync("/api/v1/auth/support/extend", null, Ct);
        Assert.Equal(HttpStatusCode.Conflict, extended.StatusCode);
        Assert.Contains("120 minutos", await extended.Content.ReadAsStringAsync(Ct));
        Assert.True((await inside.PostAsync("/api/v1/auth/support/end", null, Ct)).IsSuccessStatusCode);
        Assert.Equal(mails, host.Host.Mail.To("hmendoza@tecnosur.ec").Count);
    }

    [Fact]
    public async Task Access_shows_who_lacks_two_factor_and_the_current_address()
    {
        using var admin = await host.LoginAsync();
        var access = await admin.GetFromJsonAsync<JsonElement>($"{Root}/access", Ct);
        Assert.Equal(SettingsHost.Address, access.GetProperty("ip").GetString());
        Assert.False(access.GetProperty("myTwoFactor").GetBoolean());
        Assert.Equal(access.GetProperty("admins").GetInt32(), access.GetProperty("adminsWithoutTwoFactor").GetInt32());
    }

    [Fact]
    public async Task Audit_can_hide_what_happens_in_test_spaces()
    {
        using var admin = await host.LoginAsync();
        await host.SqlAsync("""
            insert into audit_logs (id, scope, category, company_id, occurred_at, user_name, action, description, automatic, sensitive, result)
            select gen_random_uuid(), 'Platform', 'System', id, now(), 'Sistema', 'prueba.oculta', 'Marca-de-prueba.', true, false, 'Success' from companies where name = 'TecnoSur'
            """);
        async Task<int> Count(string more) => (await admin.GetFromJsonAsync<JsonElement>("/api/plataforma/auditoria?texto=Marca-de-prueba" + more, Ct)).GetProperty("items").GetArrayLength();
        await host.SqlAsync("update companies set is_test = true where name = 'TecnoSur'");
        try
        {
            Assert.Equal(1, await Count(""));
            Assert.Equal(0, await Count("&ocultarPruebas=true"));
        }
        finally { await host.SqlAsync("update companies set is_test = false where name = 'TecnoSur'"); }
    }

    [Fact]
    public async Task Notices_follow_what_is_pending()
    {
        using var admin = await host.LoginAsync();
        async Task<Dictionary<string, string>> Notices() => (await admin.GetFromJsonAsync<JsonElement>($"{Root}/notices", Ct)).EnumerateArray()
            .ToDictionary(n => n.GetProperty("section").GetString()!, n => n.GetProperty("text").GetString()!);
        await host.SqlAsync("""
            insert into audit_logs (id, scope, category, occurred_at, user_name, action, description, automatic, sensitive, result)
            values (gen_random_uuid(), 'Platform', 'System', now(), 'Sistema', 'backup.created', 'Copia de prueba.', true, false, 'Success')
            """);
        Assert.Equal("Copias solo en el servidor", (await Notices())["retention"]);
        Assert.True((await SettingsHost.SaveAsync(admin, "server", d => { d["credit"] = 96.4; d["freePlanEnds"] = DateTime.UtcNow.AddDays(200).ToString("yyyy-MM-dd"); })).IsSuccessStatusCode);
        Assert.False((await Notices()).ContainsKey("server"));
        Assert.True((await SettingsHost.SaveAsync(admin, "server", d => d["credit"] = 39.99)).IsSuccessStatusCode);
        Assert.Equal("Queda poco crédito", (await Notices())["server"]);
        Assert.True((await SettingsHost.SaveAsync(admin, "server", d => d["freePlanEnds"] = DateTime.UtcNow.AddDays(20).ToString("yyyy-MM-dd"))).IsSuccessStatusCode);
        Assert.StartsWith("El plan gratuito vence en", (await Notices())["server"]);
        await ErrorsAsync(await SettingsHost.SaveAsync(admin, "server", d => d["credit"] = -1));

        await host.SqlAsync("insert into backup_downloads (id, token_hash, file_name, created_at, expires_at, completed_at) values (gen_random_uuid(), md5(random()::text), 'nexo.tar.gz', now(), now(), now())");
        Assert.False((await Notices()).ContainsKey("retention"));
    }

    [Fact]
    public async Task Read_only_sections_show_real_data_without_exposing_the_connection()
    {
        using var admin = await host.LoginAsync();
        var database = await admin.GetFromJsonAsync<JsonElement>($"{Root}/database", Ct);
        Assert.StartsWith("18", database.GetProperty("version").GetString());
        Assert.Equal(0, database.GetProperty("pending").GetInt32());
        Assert.True(database.GetProperty("rlsActive").GetBoolean());
        var all = "";
        foreach (var path in new[] { "server", "domain", "database", "versions", "retention", "integrations" }) all += await admin.GetStringAsync($"{Root}/{path}", Ct);
        Assert.DoesNotContain("Password", all);
        Assert.DoesNotContain(NexoApiFactory.AppRolePassword, all);
    }

    [Fact]
    public async Task Personal_alerts_keep_their_locks_and_arrive_once()
    {
        using var admin = await host.LoginAsync("sofia.ortega@nexogestion.app");
        var saved = await SettingsHost.SaveAsync(admin, "alerts", d => d["channels"]!["service"] = new JsonObject { ["app"] = false, ["push"] = false, ["email"] = false });
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
        var service = (await saved.Content.ReadFromJsonAsync<JsonObject>(Ct))!["data"]!["channels"]!["service"]!;
        Assert.Equal((true, false, true), ((bool)service["app"]!, (bool)service["push"]!, (bool)service["email"]!));

        await host.SqlAsync("""
            insert into audit_logs (id, scope, category, occurred_at, user_name, action, description, automatic, sensitive, result)
            values (gen_random_uuid(), 'Platform', 'System', now(), 'Sistema', 'backup.failed', 'Falló la copia de prueba.', true, false, 'Error')
            """);
        for (var i = 0; i < 2; i++)
        {
            await using var scope = host.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<Nexo.Api.Modules.PlatformSettings.PlatformAlerts>().RunAsync(Ct);
        }
        Assert.Single(host.Host.Mail.To("sofia.ortega@nexogestion.app"), m => m.Heading == "Falló la copia de seguridad");
        var list = await admin.GetFromJsonAsync<JsonElement>("/api/v1/platform/alerts", Ct);
        Assert.True(list.GetProperty("unread").GetInt32() > 0);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync("/api/v1/platform/alerts/read", null, Ct)).StatusCode);
        Assert.Equal(0, (await admin.GetFromJsonAsync<JsonElement>("/api/v1/platform/alerts", Ct)).GetProperty("unread").GetInt32());
    }
}

public sealed class PlatformSettingsRulesTests
{
    [Theory]
    [InlineData("190.152.14.7", "190.152.14.7")]
    [InlineData(" 190.152.14.7/24 ", "190.152.14.0/24")]
    [InlineData("2001:db8::1/32", "2001:db8::/32")]
    [InlineData("0.0.0.0/0", null)]
    [InlineData("190.152.14", null)]
    [InlineData("190.152.14.7/33", null)]
    [InlineData("hola", null)]
    public void Networks_are_normalized(string typed, string? expected) => Assert.Equal(expected, AllowedNetworks.Normalize(typed));

    [Fact]
    public void Networks_match_mapped_addresses()
    {
        Assert.True(AllowedNetworks.Allows([], null));
        Assert.True(AllowedNetworks.Allows(["190.152.14.0/24"], IPAddress.Parse("::ffff:190.152.14.7")));
        Assert.False(AllowedNetworks.Allows(["190.152.14.0/24"], IPAddress.Parse("190.152.15.7")));
        Assert.False(AllowedNetworks.Allows(["190.152.14.0/24"], null));
    }

    [Fact]
    public void Port_25_and_mailpit_are_warned()
    {
        Assert.Contains(MailRules.Warnings("smtp.ejemplo.com", 25, "StartTls", true), w => w.Contains("puerto 25"));
        Assert.Empty(MailRules.Warnings("smtp.ejemplo.com", 587, "StartTls", true));
        Assert.Contains(MailRules.Warnings("mailpit", 1025, "None", true), w => w.Contains("Mailpit"));
        Assert.Empty(MailRules.Warnings("mailpit", 1025, "None", false));
        Assert.Equal("ses", MailRules.Guess("email-smtp.sa-east-1.amazonaws.com"));
    }

    [Fact]
    public void The_domain_check_says_what_is_missing()
    {
        var ses = MailRules.Presets.First(p => p.Key == "ses");
        string[] States(IReadOnlyList<string>? texts, IReadOnlyList<string> selectors, IReadOnlyList<string> keys, bool unknown, IReadOnlyList<string>? dmarc) =>
            [.. Modules.PlatformSettings.DomainCheck.Evaluate(ses, texts, selectors, keys, unknown, dmarc).Select(r => r.State)];
        Assert.Equal(["ok", "ok", "ok"], States(["v=spf1 include:amazonses.com ~all"], ["abc"], ["abc"], false, ["v=DMARC1; p=none"]));
        Assert.Equal(["warn", "missing", "missing"], States(["v=spf1 include:otro.test ~all"], ["abc"], [], false, []));
        Assert.Equal(["missing", "unknown", "unknown"], States(["google-site-verification=1"], [], [], false, null));
        Assert.Equal(["unknown", "unknown", "unknown"], States(null, ["abc"], [], true, null));
    }

    [Fact]
    public void Free_plan_warnings_start_at_40_dollars_and_30_days()
    {
        var today = new DateOnly(2026, 12, 23);
        Assert.False(new ServerSettings { Credit = 40 }.CreditLow);
        Assert.True(new ServerSettings { Credit = 39.99m }.CreditLow);
        Assert.False(new ServerSettings().CreditLow);
        Assert.False(new ServerSettings { FreePlanEnds = today.AddDays(31) }.EndsSoon(today));
        Assert.True(new ServerSettings { FreePlanEnds = today.AddDays(30) }.EndsSoon(today));
    }

    [Fact]
    public void The_brand_reaches_the_emails_and_cannot_inject_html()
    {
        var message = new EmailMessage("a@ejemplo.test", "Hola", "Hola", ["Texto"]) { ActionUrl = "https://nexo.test" };
        var brand = new PlatformBrand("Mi <b>Nexo", "#0d9488", [1, 2, 3], "Pie & legal");
        foreach (var layout in Enum.GetValues<EmailLayout>())
        {
            var html = EmailTemplate.Html(message with { Layout = layout }, platform: brand);
            Assert.Contains("#0d9488", html);
            Assert.Contains("Mi &lt;b&gt;Nexo", html);
            Assert.Contains("Pie &amp; legal", html);
            Assert.Contains("data:image/png;base64,AQID", html);
            Assert.Contains("cid:", EmailTemplate.ToMime(message with { Layout = layout }, new EmailOptions(), brand).HtmlBody);
        }
    }

    [Fact]
    public void Lockdowns_stay_even_if_the_stored_value_turns_them_off()
    {
        var alerts = new PlatformAlertSettings { Channels = new Dictionary<string, AlertChannels> { ["audit"] = new(false, false, false), ["digest"] = new(false, false, false) } };
        Assert.Equal(new AlertChannels(true, true, true), alerts.For("audit"));
        Assert.Equal(new AlertChannels(false, false, false), alerts.For("digest"));
    }
}
