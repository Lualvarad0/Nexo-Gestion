using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Application.Common;
using Nexo.Domain.Service;
using Nexo.Infrastructure.Persistence;
using Nexo.Infrastructure.Seeding;

namespace Nexo.Api.IntegrationTests;

public sealed class QuoteSeedTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    [Fact]
    public async Task Production_keeps_empty_quote_even_with_seed_enabled()
    {
        var ct = TestContext.Current.CancellationToken;
        using var scope = factory.Services.CreateScope();
        var db = (NexoDbContext)scope.ServiceProvider.GetRequiredService<ISystemDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var sample = await db.ServiceOrders.FirstAsync(o => o.Number == 1036, ct);
        var now = DateTimeOffset.UtcNow;
        var actor = sample.TechnicianUserId;
        var order = ServiceOrder.Receive(sample.CompanyId, 990001, sample.CustomerId, null, "Laptop", "Test",
            "Seed", "TEST-0", "", "", "Falla", actor, actor, now);
        order.Advance(ServiceOrderStatus.Diagnosing, actor, now);
        order.UpdateWork("Diagnóstico", "", 0);
        order.Advance(ServiceOrderStatus.PendingApproval, actor, now);
        db.ServiceOrders.Add(order);
        await db.SaveChangesAsync(ct);
        await scope.ServiceProvider.GetRequiredService<DevSeeder>().SeedAsync(ct, development: false);
        db.ChangeTracker.Clear();
        var saved = await db.ServiceOrders.Include(o => o.Parts).SingleAsync(o => o.Id == order.Id, ct);
        Assert.Equal(ServiceOrderStatus.PendingApproval, saved.Status);
        Assert.Empty(saved.Parts);
        Assert.Null(saved.QuoteToken);
        Assert.Equal(0m, saved.ServiceCost);
        Assert.True(saved.SendQuote(15, "", now).IsFailure);
    }
}
