using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Application.Common;
using Nexo.Domain.Service;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Api.IntegrationTests;

public sealed class MessagingTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    [Fact]
    public async Task Concurrent_submission_and_retry_queue_only_one_quote()
    {
        var ct = TestContext.Current.CancellationToken;
        var (client, auth) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var options = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/v1/service/form-options", ct);
        var customerId = options.GetProperty("customers")[0].GetProperty("id").GetGuid();
        const string root = "/api/v1/service/orders";
        using var created = await client.PostAsJsonAsync(root, new
        {
            customerId, technicianId = auth.Session.User.Id, deviceType = "Laptop", brand = "Asus",
            model = "Prueba", serialNumber = "QA-M10", reportedIssue = "No carga"
        }, ct);
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(ct)).GetProperty("id").GetGuid();
        var path = $"{root}/{id}";
        (await client.PostAsJsonAsync(path + "/advance", new { status = "Diagnosing" }, ct)).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync(path + "/work", new { diagnosis = "Falla de carga", workPerformed = "Revisión", serviceCost = 0 }, ct)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync(path + "/parts", new { description = "Diagnóstico", quantity = 1, unitPrice = 25, labor = true }, ct)).EnsureSuccessStatusCode();
        var order = await client.GetFromJsonAsync<System.Text.Json.JsonElement>(path, ct);
        var submit = new { status = "PendingApproval", revision = order.GetProperty("revision").GetUInt32() };
        Task<HttpResponseMessage> Send() => client.PostAsJsonAsync(path + "/advance", submit, ct);
        var requests = await Task.WhenAll(Send(), Send());
        Assert.Single(requests, r => r.IsSuccessStatusCode);
        Assert.Single(requests, r => r.StatusCode == HttpStatusCode.Conflict);
        using var retry = await Send();
        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ISystemDbContext>();
        Assert.Equal(1, await db.OrderNotices.CountAsync(n => n.OrderId == id && n.Kind == "Presupuesto", ct));
    }

    [Fact]
    public void Only_connected_instances_precede_the_free_fallback()
    {
        const string phone = "099 000 0000";
        Assert.Equal("593990000000", OrderChannels.Phone(phone));
        Assert.Equal(MessageChannel.Evolution, OrderChannels.Select(true, phone, "test@example.test"));
        Assert.Equal(MessageChannel.Email, OrderChannels.Select(false, phone, "test@example.test"));
        Assert.Equal(MessageChannel.Manual, OrderChannels.Select(false, phone, null));
        Assert.Equal(MessageChannel.Unavailable, OrderChannels.Select(false, null, null));
        Assert.True(OrderMessages.Valid(new Dictionary<string,string>(OrderMessages.Defaults)));
    }

    [Fact]
    public async Task Receipts_are_authenticated_monotonic_and_incoming_text_is_unique()
    {
        var ct = TestContext.Current.CancellationToken;
        using var scope = factory.Services.CreateScope();
        var db = (NexoDbContext)scope.ServiceProvider.GetRequiredService<ISystemDbContext>();
        var order = await db.ServiceOrders.FirstAsync(o => o.Number == 1036, ct);
        order.EnableTracking();
        var notice = OrderNotice.Schedule(order, "Entrega", DateTimeOffset.UtcNow);
        notice.Completed = DateTimeOffset.UtcNow;
        notice.Outcome = "WhatsApp · enviado";
        notice.Sent("qa-status","593990000000");
        var failed = OrderNotice.Schedule(order, "Recibido", DateTimeOffset.UtcNow.AddDays(-2));
        failed.Completed = failed.Due;
        failed.Outcome = "WhatsApp · enviado";
        failed.Body = "Seguimiento de " + order.Code;
        failed.Sent("qa-fail", "593990000001");
        var mail = OrderNotice.Schedule(order, "Presupuesto", failed.Due);
        mail.Completed = mail.Due;
        mail.Outcome = "Correo · enviado";
        db.OrderNotices.AddRange(notice, failed, mail);
        await db.SaveChangesAsync(ct);

        using var app = factory.WithWebHostBuilder(b => b.UseSetting("Evolution:Key", "unit-test-wa-local"));
        using var client = app.CreateClient();
        const string url = "/api/evolution/events";
        var instance = $"nexo-{order.CompanyId:N}";
        object Update(string status) => new { instance, @event = "messages.update", data = new { keyId = "qa-status", status } };
        using var unauth = await client.PostAsJsonAsync(url, Update("READ"), ct);
        Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);
        client.DefaultRequestHeaders.Add("X-Nexo-Key", Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes("unit-test-wa-local"), Encoding.UTF8.GetBytes(instance))));
        foreach (var status in new[] { "READ", "DELIVERY_ACK", "ERROR", "READ" })
        {
            using var response = await client.PostAsJsonAsync(url, Update(status), ct);
            response.EnsureSuccessStatusCode();
        }
        using var wrongCompany = await client.PostAsJsonAsync(url,
            new { instance = $"nexo-{Guid.NewGuid():N}", @event = "messages.update", data = new { keyId = "qa-fail", status = "READ" } }, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongCompany.StatusCode);
        using var failure = await client.PostAsJsonAsync(url,
            new { instance, @event = "messages.update", data = new { keyId = "qa-fail", status = "ERROR" } }, ct);
        failure.EnsureSuccessStatusCode();
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var detail = await owner.GetFromJsonAsync<System.Text.Json.JsonElement>($"/api/v1/service/orders/{order.Id}", ct);
        var manual = Assert.Single(detail.GetProperty("activity").EnumerateArray(),
            e => e.TryGetProperty("receipt", out var state) && state.GetString() == "falló");
        Assert.Equal(failed.Body, manual.GetProperty("manual").GetString());
        Assert.True(manual.GetProperty("unseen").GetBoolean());
        var before = detail.GetProperty("activity").EnumerateArray().Single(e => e.GetProperty("kind").GetString() == "Correo");
        Assert.True(before.GetProperty("unseen").GetBoolean());
        using var tracking = new HttpRequestMessage(HttpMethod.Get, $"/api/servicio/presupuesto/{order.Number}");
        tracking.Headers.Add("X-Quote-Token", order.QuoteToken.ToString());
        using var opened = await client.SendAsync(tracking, ct);
        opened.EnsureSuccessStatusCode();
        var after = await owner.GetFromJsonAsync<System.Text.Json.JsonElement>($"/api/v1/service/orders/{order.Id}", ct);
        var events = after.GetProperty("activity").EnumerateArray().ToList();
        var email = events.Single(e => e.GetProperty("kind").GetString() == "Correo");
        Assert.False(email.GetProperty("unseen").GetBoolean());
        Assert.Equal("✓ enviado", email.GetProperty("receipt").GetString());
        Assert.False(email.TryGetProperty("readAt", out var read) && read.ValueKind == System.Text.Json.JsonValueKind.String);
        Assert.NotNull(email.GetProperty("trackingOpenedAt").GetString());
        var wa = events.Single(e => e.TryGetProperty("receipt", out var receipt) && receipt.GetString() == "✓✓ leído");
        Assert.NotNull(wa.GetProperty("readAt").GetString());
        Assert.NotNull(wa.GetProperty("trackingOpenedAt").GetString());
        Assert.False(wa.GetProperty("unseen").GetBoolean());
        await db.Entry(notice).ReloadAsync(ct);
        Assert.NotNull(notice.Read);
        Assert.NotNull(notice.Delivered);
        Assert.False(notice.Failed);
        var incoming = new { instance, @event = "messages.upsert", data = new {
            key = new { id = "incoming-test", fromMe = false, remoteJid = "593990000000@s.whatsapp.net" },
            message = new { conversation = "Gracias por avisarme" } } };
        for (var i = 0; i < 2; ++i)
        {
            using var response = await client.PostAsJsonAsync(url, incoming, ct);
            response.EnsureSuccessStatusCode();
        }
        Assert.Equal(1, await db.Set<ServiceOrderNote>().CountAsync(n => n.ExternalId == "incoming-test", ct));
    }
}
