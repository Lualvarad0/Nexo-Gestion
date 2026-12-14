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

public sealed class MessagingTests(NexoApiFactory factory)
{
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
        db.OrderNotices.AddRange(notice, failed);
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
