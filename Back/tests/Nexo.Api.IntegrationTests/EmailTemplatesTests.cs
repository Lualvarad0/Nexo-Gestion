using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Application.Common;
using Nexo.Infrastructure.Persistence;
using Nexo.Infrastructure.Services;

namespace Nexo.Api.IntegrationTests;

/// <summary>Las plantillas son de toda la plataforma: cada prueba deja la suya como estaba.</summary>
public sealed class EmailTemplatesTests(ActivationHost host) : IClassFixture<ActivationHost>
{
    private const string Url = "/api/v1/platform/email-templates";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonNode> CurrentAsync(HttpClient client, string key) =>
        (await client.GetFromJsonAsync<JsonNode>(Url, Ct))!["templates"]!.AsArray().Single(t => (string)t!["key"]! == key)!;

    private static async Task<HttpResponseMessage> SaveAsync(HttpClient client, string key, Action<JsonNode> change, int? version = null)
    {
        var current = (await CurrentAsync(client, key))["current"]!;
        var content = current["content"]!.DeepClone();
        change(content);
        return await client.PutAsJsonAsync($"{Url}/{key}", new { content, version = version ?? (int)current["version"]! }, Ct);
    }

    private static async Task RestoreOriginalAsync(HttpClient client, string key) =>
        (await client.PostAsJsonAsync($"{Url}/{key}/versions/1/restore", new { version = (int)(await CurrentAsync(client, key))["current"]!["version"]! }, Ct)).EnsureSuccessStatusCode();

    private NexoDbContext Db(IServiceScope scope) => (NexoDbContext)scope.ServiceProvider.GetRequiredService<ISystemDbContext>();

    [Fact]
    public async Task Only_the_superadmin_gets_the_ten_original_templates()
    {
        using var owner = await host.LoginAsync("hmendoza@tecnosur.ec");
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync(Url, Ct)).StatusCode);
        using var platform = await host.LoginAsync("andres@nexogestion.app");
        var body = (await platform.GetFromJsonAsync<JsonNode>(Url, Ct))!;
        Assert.Equal(13, body["templates"]!.AsArray().Count);
        Assert.Equal("andres@nexogestion.app", (string)body["server"]!["myEmail"]!);
        Assert.DoesNotContain("password\":\"", body["server"]!.ToJsonString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Saving_changes_the_next_real_email_and_the_expiry_and_can_be_restored()
    {
        const string key = "invitation";
        using var platform = await host.LoginAsync("andres@nexogestion.app");
        try
        {
            var saved = await SaveAsync(platform, key, c => { c["subject"] = "Entra a {{empresa}} <ya>"; c["lifetimeDays"] = 14; c["senderName"] = "Equipo Nexo"; });
            Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
            Assert.Equal("Cambió: Remitente, Asunto, Vencimiento", (string)(await saved.Content.ReadFromJsonAsync<JsonNode>(Ct))!["summary"]!);
            Assert.True((bool)(await CurrentAsync(platform, key))["edited"]!);

            var (company, email, _) = await host.InviteOwnerAsync();
            var mail = host.Mail.To(email)[^1];
            Assert.Matches("^Entra a Taller .+ <ya>$", mail.Subject);
            Assert.Equal("Equipo Nexo", EmailTemplate.ToMime(mail, new EmailOptions()).From.Mailboxes.Single().Name);
            using var scope = host.Host.Services.CreateScope();
            var db = Db(scope);
            var invitation = await db.Invitations.SingleAsync(i => i.CompanyId == company, Ct);
            Assert.Equal(TimeSpan.FromDays(14), invitation.ExpiresAt - invitation.SentAt);
            var audit = await db.AuditLogs.Where(a => a.Action == "email_template.saved").OrderByDescending(a => a.OccurredAt).FirstAsync(Ct);
            Assert.Equal("Invitación a empresa nueva", audit.ObjectName);

            // Guardar sobre una versión que ya no es la vigente no pisa el trabajo de nadie.
            Assert.Equal(HttpStatusCode.Conflict, (await SaveAsync(platform, key, c => c["title"] = "Otro", version: 1)).StatusCode);
        }
        finally
        {
            await RestoreOriginalAsync(platform, key);
        }
        var restored = await CurrentAsync(platform, key);
        Assert.False((bool)restored["edited"]!);
        Assert.Equal("Volvió al texto original", (string)restored["current"]!["summary"]!);
        var versions = (await platform.GetFromJsonAsync<JsonNode>($"{Url}/{key}/versions", Ct))!.AsArray();
        Assert.Equal(1, (int)versions[^1]!["version"]!);
        Assert.True(versions.Count >= 3);
    }

    [Theory]
    [InlineData("body", "Hola {{contraseña}}")]
    [InlineData("subject", "{{empresa")]
    [InlineData("button", "  ")]
    [InlineData("replyTo", "sin-arroba")]
    [InlineData("senderName", "Nexo\r\nBcc: x@x.ec")]
    public async Task An_invalid_template_is_neither_saved_nor_tested(string field, string value)
    {
        using var platform = await host.LoginAsync("andres@nexogestion.app");
        var before = (await CurrentAsync(platform, "welcome"))["current"]!;
        var saved = await SaveAsync(platform, "welcome", c => c[field] = value);
        Assert.Equal(HttpStatusCode.BadRequest, saved.StatusCode);
        Assert.Contains(field, await saved.Content.ReadAsStringAsync(Ct));
        var content = before["content"]!.DeepClone();
        content[field] = value;
        Assert.Equal(HttpStatusCode.BadRequest, (await platform.PostAsJsonAsync($"{Url}/welcome/test", new { content, sample = 0, to = "prueba-mala@ejemplo.test" }, Ct)).StatusCode);
        Assert.Equal((int)before["version"]!, (int)(await CurrentAsync(platform, "welcome"))["current"]!["version"]!);
        Assert.Empty(host.Mail.To("prueba-mala@ejemplo.test"));
    }

    [Fact]
    public async Task The_preview_is_the_same_email_that_is_sent_as_a_test_and_its_link_activates_nothing()
    {
        using var platform = await host.LoginAsync("andres@nexogestion.app");
        var before = await CurrentAsync(platform, "invitation");
        var content = before["current"]!["content"]!.DeepClone();
        content["title"] = "<i>Hola</i> {{nombre}}";
        var preview = (await (await platform.PostAsJsonAsync($"{Url}/invitation/preview", new { content, sample = 1, highlight = false }, Ct)).Content.ReadFromJsonAsync<JsonNode>(Ct))!;
        Assert.Contains("&lt;i&gt;Hola&lt;/i&gt; Andrea", (string)preview["html"]!);
        Assert.Equal("Te invitaron a Systecompu en Nexo Gestión".Length, (int)preview["subjectLength"]!);

        const string to = "prueba-plantilla@ejemplo.test";
        (await platform.PostAsJsonAsync($"{Url}/invitation/test", new { content, sample = 1, to }, Ct)).EnsureSuccessStatusCode();
        var mail = host.Mail.To(to)[^1];
        Assert.StartsWith("[Prueba] ", mail.Subject);
        Assert.Null(mail.Tracking);
        Assert.Equal((string)preview["html"]!, EmailTemplate.Html(mail with { Subject = mail.Subject["[Prueba] ".Length..] }));
        using var client = host.Client();
        var opened = await client.PostAsJsonAsync("/api/v1/auth/invitations/open", new { token = host.Mail.Token(to) }, Ct);
        Assert.Equal("Invalid", (string)(await opened.Content.ReadFromJsonAsync<JsonNode>(Ct))!["state"]!);
        Assert.True((int)(await CurrentAsync(platform, "invitation"))["metrics"]!["sent"]! >= (int)before["metrics"]!["sent"]!);
    }

    [Fact]
    public async Task Metrics_follow_an_invitation_from_sent_to_activated()
    {
        using var platform = await host.LoginAsync("andres@nexogestion.app");
        async Task<int[]> Read(string key)
        {
            var m = (await CurrentAsync(platform, key))["metrics"]!;
            return [(int)m["sent"]!, (int)m["opened"]!, (int)m["clicked"]!, (int?)m["activated"] ?? -1];
        }
        // Otras pruebas invitan a la vez: los totales solo pueden crecer.
        static void AtLeast(int[] expected, int[] actual) => Assert.All(expected.Zip(actual), p => Assert.True(p.Second >= p.First, $"{p.Second} < {p.First}"));
        int[] start = await Read("invitation"), welcome = await Read("welcome");
        var (_, email, token) = await host.InviteOwnerAsync();
        var mail = host.Mail.To(email)[^1];
        Assert.DoesNotContain("correo=", EmailTemplate.Text(mail));
        using var client = host.Client();
        var pixel = new Uri(mail.Tracking!.PixelUrl).PathAndQuery;
        var image = await client.GetAsync(pixel, Ct);
        Assert.Equal("image/gif", image.Content.Headers.ContentType!.MediaType);
        await client.GetAsync(pixel, Ct);
        AtLeast([start[0] + 1, start[1] + 1, start[2], start[3]], await Read("invitation"));

        var id = mail.Tracking.ButtonUrl!.Split("correo=")[1];
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/v1/correos/{id}/clic", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/v1/correos/{Guid.NewGuid()}/clic", null, Ct)).StatusCode);
        await host.AcceptAsync(token);
        AtLeast([start[0] + 1, start[1] + 1, start[2] + 1, start[3] + 1], await Read("invitation"));
        AtLeast([welcome[0] + 1], await Read("welcome"));
        using var scope = host.Host.Services.CreateScope();
        var delivery = await Db(scope).EmailDeliveries.SingleAsync(d => d.Id == Guid.Parse(id), Ct);
        Assert.True(delivery is { Key: "invitation", OpenedAt: not null, ClickedAt: not null, InvitationId: not null } && delivery.OpenedAt < delivery.ClickedAt);
        Assert.StartsWith("¡Bienvenido a Nexo Gestión, Hernán!", host.Mail.To(email)[^1].Subject);
    }

    [Fact]
    public async Task Suspending_and_reactivating_use_their_templates()
    {
        var (company, email, owner, _) = await host.ActivateOwnerAsync();
        owner.Dispose();
        using var platform = await host.LoginAsync("andres@nexogestion.app");
        (await platform.PostAsJsonAsync($"/api/v1/platform/companies/{company}/suspend", new { reason = "Factura 001 pendiente" }, Ct)).EnsureSuccessStatusCode();
        var suspended = host.Mail.To(email)[^1];
        Assert.EndsWith("está suspendido", suspended.Subject);
        Assert.StartsWith("mailto:", suspended.ActionUrl);
        Assert.Contains(suspended.Details, d => d is { Label: "Motivo", Value: "Factura 001 pendiente" });
        (await platform.PostAsJsonAsync($"/api/v1/platform/companies/{company}/reactivate", new { note = "Pagó la factura" }, Ct)).EnsureSuccessStatusCode();
        Assert.EndsWith("ya está activa otra vez", host.Mail.To(email)[^1].Subject);
    }
}
