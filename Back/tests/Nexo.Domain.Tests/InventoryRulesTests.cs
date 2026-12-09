using Nexo.Domain.Catalog;
using Nexo.Domain.Inventory;
using Nexo.Domain.Tools;

namespace Nexo.Domain.Tests;

public sealed class InventoryRulesTests
{
    private static readonly Guid Company = Guid.CreateVersion7();

    private static Product Ssd() => Product.Create("SSD", "SSD Kingston A400 480 GB", "Almacenamiento", "Intcomex", 24, 39, null, false, 3);

    [Fact]
    public void Average_cost_is_weighted_by_stock_and_resets_when_there_was_no_stock()
    {
        var ssd = Ssd();
        ssd.ApplyPurchaseCost(stockBefore: 4, quantity: 6, unitCost: 29);
        Assert.Equal(27m, ssd.Cost); // (4·24 + 6·29) / 10
        ssd.ApplyPurchaseCost(stockBefore: 0, quantity: 2, unitCost: 31.5m);
        Assert.Equal(31.5m, ssd.Cost);
    }

    [Fact]
    public void Stock_never_goes_negative_unless_the_company_allows_it()
    {
        var level = StockLevel.Create(Company, Guid.NewGuid(), Guid.NewGuid());
        level.Add(1);
        Assert.True(level.Remove(2, "Bodega").IsFailure);
        Assert.Equal(1m, level.Quantity);
        Assert.True(level.Remove(2, "Bodega", allowNegative: true).IsSuccess);
        Assert.Equal(-1m, level.Quantity);
    }

    [Fact]
    public void Reservations_reduce_availability_and_are_released_or_consumed()
    {
        var level = StockLevel.Create(Company, Guid.NewGuid(), Guid.NewGuid());
        level.Add(2);
        Assert.True(level.Reserve(1, "Bodega").IsSuccess);
        Assert.Equal(1m, level.Available);
        Assert.True(level.Reserve(2, "Bodega").IsFailure); // solo queda 1 disponible
        Assert.True(level.Remove(2, "Bodega").IsFailure); // no se puede vender lo reservado
        level.Release(1);
        Assert.Equal(2m, level.Available);

        var reservation = StockReservation.Create(Company, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, DateTimeOffset.UtcNow);
        Assert.True(reservation.Close(ReservationStatus.Consumed, DateTimeOffset.UtcNow).IsSuccess);
        Assert.True(reservation.Close(ReservationStatus.Released, DateTimeOffset.UtcNow).IsFailure);
    }

    [Fact]
    public void Fractional_supplies_need_decimals_and_whole_items_do_not_accept_them()
    {
        var paste = Product.Create("MX4", "Pasta térmica", "Limpieza", "", 9.5m, 0, null, false, 2);
        Assert.True(paste.ConfigureItem(ItemKind.Supply, UnitOfMeasure.Syringe, true, false, null).IsSuccess);
        Assert.True(paste.ValidateQuantity(0.25m).IsSuccess);
        var ssd = Ssd();
        Assert.True(ssd.ConfigureItem(ItemKind.SparePart, UnitOfMeasure.Unit, false, false, null).IsSuccess);
        Assert.True(ssd.ValidateQuantity(0.5m).IsFailure);
        Assert.False(paste.IsBillable);
        Assert.True(ssd.IsBillable);
    }

    [Fact]
    public void Billable_spare_parts_and_charged_supplies_need_a_price()
    {
        var part = Product.Create("BIS", "Bisagra", "Carcasas", "", 9, 0, null, false, 2);
        Assert.True(part.ConfigureItem(ItemKind.SparePart, UnitOfMeasure.Unit, false, false, null).IsFailure);
        var cable = Product.Create("UTP", "Cable UTP", "Redes", "", 0.35m, 0, null, false, 100);
        Assert.True(cable.ConfigureItem(ItemKind.Supply, UnitOfMeasure.Meter, true, chargedPerUnit: true, null).IsFailure);
        Assert.True(cable.ConfigureItem(ItemKind.Supply, UnitOfMeasure.Meter, true, chargedPerUnit: false, null).IsSuccess);
    }

    [Fact]
    public void Confirmed_materials_freeze_cost_and_give_customer_total_cost_and_margin()
    {
        var order = Guid.NewGuid();
        var ssd = OrderMaterial.Draft(Company, order, null, Guid.NewGuid(), Guid.NewGuid(), 1, 24, 39, charged: true, suggested: false).Value;
        var paste = OrderMaterial.Draft(Company, order, null, Guid.NewGuid(), Guid.NewGuid(), 0.25m, 9.5m, 0, charged: false, suggested: true).Value;
        Assert.True(ssd.Confirm(25, Guid.NewGuid(), DateTimeOffset.UtcNow).IsSuccess);
        Assert.True(ssd.Change(2, Guid.NewGuid(), 39, true).IsFailure); // confirmado: solo con ajuste

        var summary = MaterialsSummary.Of([ssd, paste], labor: 25);
        Assert.Equal(39m, summary.ChargedMaterials);
        Assert.Equal(64m, summary.CustomerTotal);
        Assert.Equal(27.38m, summary.MaterialsCost); // 25 + 0.25·9.5 = 27.375 → 2.38 redondeado por línea
        Assert.Equal(36.62m, summary.Margin);
    }

    [Fact]
    public void Tools_are_lent_returned_sent_to_maintenance_and_retired_without_being_deleted()
    {
        var today = new DateOnly(2026, 12, 7);
        var tool = Tool.Create(Company, "ht-001", "Multímetro", "Medición", ToolStatus.Available, "Bodega", null, null, null);
        var tech = Guid.NewGuid();
        Assert.True(tool.Lend(tech, "Marco Vélez", LoanDestination.Visit, today.AddDays(2), today, tech).IsSuccess);
        Assert.Equal(ToolStatus.InField, tool.Status);
        Assert.True(tool.IsOverdue(today.AddDays(3)));
        Assert.True(tool.Retire("Se quemó", today).IsFailure); // primero debe volver
        Assert.True(tool.Return("Bueno", null, today.AddDays(1)).IsSuccess);
        Assert.True(tool.SendToMaintenance("Calibración", today).IsSuccess);
        Assert.True(tool.ReceiveFromMaintenance(today.AddMonths(6), today).IsSuccess);
        Assert.True(tool.Retire("Obsoleta", today).IsSuccess);
        Assert.Equal(ToolStatus.Retired, tool.Status);
        Assert.Single(tool.Loans);
        Assert.True(tool.History.Count >= 5);
    }
}
