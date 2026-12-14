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
        db.OrderNotices.Add(notice);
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
