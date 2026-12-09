using Microsoft.EntityFrameworkCore;
using Nexo.Domain.Inventory;
using Nexo.Domain.Platform;

namespace Nexo.Infrastructure.Seeding;

/// <summary>Existencias, series, kardex y tomas físicas del prototipo.</summary>
public sealed partial class DevSeeder
{
    private readonly Dictionary<string, Location> _locations = [];

    /// <summary>
    /// Bases cargadas antes de existir el módulo de stock: agrega las existencias de ejemplo sin tocar lo demás.
    /// Solo corre si ninguna empresa de ejemplo tiene stock todavía.
    /// </summary>
    private async Task SeedMissingStockAsync(CancellationToken ct)
    {
        if (await _db.StockLevels.AnyAsync(ct)) return;
        var companies = await _db.Companies.Where(c => c.Slug == "ws-tecnosur" || c.Slug == "ws-climatec").ToListAsync(ct);
        if (companies.Count == 0) return;

        foreach (var user in await _db.Users.ToListAsync(ct)) _users[user.Email!] = user;
        foreach (var company in companies)
        {
            foreach (var location in await _db.Locations.Where(l => l.CompanyId == company.Id).ToListAsync(ct)) _locations[location.Code] = location;
            var products = await _db.Products.Where(p => p.CompanyId == company.Id).ToDictionaryAsync(p => p.Code, p => p.Id, ct);
            if (company.Slug == "ws-tecnosur" && products.ContainsKey("GEN-CHG-90W")) SeedTecnoSurStock(company, products);
            if (company.Slug == "ws-climatec" && products.ContainsKey("TER-HON")) SeedClimatecStock(company, products);
        }
        await _db.SaveChangesAsync(ct);
        LogSeeded(0);
    }

    private void SeedTecnoSurStock(Company company, Dictionary<string, Guid> products)
    {
        SeedProductStock(company, products["LEN-E14G5"], [("b-central", 6), ("t-centro", 3), ("t-sam", 2), ("t-dau", 1)], 41,
            ["PF4K2N1A", "PF4K2N1B", "PF4K2N1C", "PF4K2N1D", "PF4K2N1E", "PF4K2N1F", "PF4K2N2A", "PF4K2N2B", "PF4K2N2C", "PF4K2N3A", "PF4K2N3B", "PF4K2N4A"]);
        SeedProductStock(company, products["EPS-L3250"], [("b-central", 2), ("t-centro", 1), ("t-sam", 0), ("t-dau", 0)], 57,
            ["X8YT004512", "X8YT004513", "X8YT004519"]);
        SeedProductStock(company, products["TPL-C6"], [("b-central", 25), ("t-centro", 8), ("t-sam", 4), ("t-dau", 0)], 96, []);
        SeedProductStock(company, products["SAM-S24C"], [("b-central", 9), ("t-centro", 2), ("t-sam", 3)], 33, ["ZQ0R7HBX1", "ZQ0R7HBX2", "ZQ0R7HBX3"]);
        SeedProductStock(company, products["KNG-A400-480"], [("b-central", 40), ("t-centro", 12), ("t-sam", 6), ("t-dau", 5)], 122, []);
        SeedProductStock(company, products["KNG-D4-8G"], [("b-central", 9), ("t-centro", 4), ("t-sam", 0)], 88, []);
        SeedProductStock(company, products["LOG-M170"], [("b-central", 60), ("t-centro", 18), ("t-sam", 10), ("t-dau", 7)], 150, []);
        SeedProductStock(company, products["FRZ-NT751"], [("b-central", 0), ("t-centro", 1)], 26, ["FZ75-22019"]);
        SeedProductStock(company, products["TPL-SG108"], [("b-central", 14), ("t-centro", 5)], 39, []);
        SeedProductStock(company, products["GEN-CHG-90W"], [("b-central", 8), ("t-centro", 2)], 18, []);

        // Toma aprobada en Bodega Central y otra en conteo en Tienda Centro (prototipo: TI-0042 y TI-0043).
        var pedro = Named("Pedro Loor").Id;
        var ricardo = Named("Ricardo Espinoza").Id;
        var approved = InventoryCount.Start(company.Id, 42, _locations["b-central"].Id, pedro, false,
            [(products["LEN-E14G5"], 6), (products["TPL-C6"], 25), (products["LOG-M170"], 60)], pedro, At("24/11/2026 08:00"));
        foreach (var (product, counted) in new[] { (products["LEN-E14G5"], 6), (products["TPL-C6"], 25), (products["LOG-M170"], 60) })
            approved.SetCounted(product, counted, null);
        approved.SubmitForReview(pedro, At("24/11/2026 17:00"));
        approved.Approve(ricardo, At("25/11/2026 09:30"));
        _db.InventoryCounts.Add(approved);

        var open = InventoryCount.Start(company.Id, 43, _locations["t-centro"].Id, pedro, false,
            [(products["LEN-E14G5"], 3), (products["EPS-L3250"], 1), (products["TPL-C6"], 8), (products["SAM-S24C"], 2),
             (products["KNG-A400-480"], 12), (products["LOG-M170"], 18)], pedro, At("01/12/2026 08:00"));
        open.SetCounted(products["LEN-E14G5"], 3, null);
        open.SetCounted(products["EPS-L3250"], 1, null);
        open.SetCounted(products["TPL-C6"], 7, null);
        open.SetCounted(products["LOG-M170"], 18, null);
        _db.InventoryCounts.Add(open);

        var kevin = Named("Kevin Jaramillo").Id;
        Movement(company, MovementType.Transfer, products["TPL-C6"], 4, "b-central", "t-sam", "Reposición de tienda", null, "01/12/2026 08:30", Named("Pedro Loor").Id);
        Movement(company, MovementType.Sale, products["LEN-E14G5"], 1, "t-centro", null, "Venta", "001-002-000004521", "01/12/2026 10:15", kevin);
    }

    private void SeedClimatecStock(Company company, Dictionary<string, Guid> products)
    {
        SeedProductStock(company, products["LG-S12ET"], [("b-uio", 11), ("t-uio", 2), ("t-cue", 3)], 64, ["LG12-77810", "LG12-77811", "LG12-77812"]);
        SeedProductStock(company, products["LG-S18ET"], [("b-uio", 2), ("t-uio", 1)], 31, ["LG18-20114"]);
        SeedProductStock(company, products["R410A-11"], [("b-uio", 14), ("t-cue", 4)], 48, []);
        SeedProductStock(company, products["CAP-355"], [("b-uio", 55), ("t-cue", 12)], 110, []);
        SeedProductStock(company, products["LG-S24ET"], [("b-uio", 3)], 10, []);
        SeedProductStock(company, products["R32-9"], [("b-uio", 8), ("t-cue", 2)], 14, []);
        SeedProductStock(company, products["TUB-CU-14"], [("b-uio", 20), ("t-cue", 6)], 30, []);
        SeedProductStock(company, products["BOM-COND"], [("b-uio", 3), ("t-cue", 1)], 6, []);
        SeedProductStock(company, products["SOP-COND"], [("b-uio", 15)], 22, []);
        SeedProductStock(company, products["TER-HON"], [("b-uio", 6)], 9, []);
    }

    /// <summary>
    /// Deja las existencias finales del prototipo con un kardex coherente: ingreso inicial el 01/09/2026 y las salidas de
    /// septiembre a noviembre repartidas por mes.
    /// </summary>
    private void SeedProductStock(Company company, Guid productId, (string Location, int Quantity)[] stock, int sold, string[] serials)
    {
        var mainLocation = stock[0].Location;
        var serialQueue = new Queue<string>(serials);
        foreach (var (code, quantity) in stock)
        {
            var location = _locations[code];
            var level = StockLevel.Create(company.Id, productId, location.Id);
            level.Add(quantity);
            _db.StockLevels.Add(level);

            var assigned = new List<string>();
            while (assigned.Count < quantity && serialQueue.Count > 0)
            {
                var serial = serialQueue.Dequeue();
                assigned.Add(serial);
                _db.SerialUnits.Add(SerialUnit.Create(company.Id, productId, serial, location.Id));
            }
            var entry = quantity + (code == mainLocation ? sold : 0);
            if (entry > 0)
                Movement(company, MovementType.Entry, productId, entry, null, code, "Inventario inicial", "Carga inicial", "01/09/2026 09:00", null, assigned);
        }

        (string Month, double Share)[] split = [("15/09/2026 12:00", 0.30), ("15/10/2026 12:00", 0.33), ("15/11/2026 12:00", 0.37)];
        var remaining = sold;
        for (var i = 0; i < split.Length && remaining > 0; i++)
        {
            var units = i == split.Length - 1 ? remaining : (int)Math.Round(sold * split[i].Share);
            if (units <= 0) continue;
            remaining -= units;
            Movement(company, MovementType.Sale, productId, units, mainLocation, null, "Ventas del mes", "Histórico", split[i].Month, null);
        }
    }

    private void Movement(Company company, MovementType type, Guid productId, int quantity, string? from, string? to, string reason,
        string? reference, string at, Guid? by, IEnumerable<string>? serials = null) =>
        _db.StockMovements.Add(StockMovement.Create(company.Id, type, productId, quantity,
            from is null ? null : _locations[from].Id, to is null ? null : _locations[to].Id, reason, reference, null, serials ?? [], At(at), by));
}
