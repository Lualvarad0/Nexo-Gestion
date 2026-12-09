using Microsoft.EntityFrameworkCore;
using Nexo.Domain.Catalog;
using Nexo.Domain.Identity;
using Nexo.Domain.Inventory;
using Nexo.Domain.Platform;

namespace Nexo.Infrastructure.Seeding;

/// <summary>
/// Rediseño de Inventario: repuestos e insumos de la maqueta, un kit por técnico con sus cantidades ideales y la receta
/// «Mantenimiento preventivo de laptop». Es idempotente: solo agrega lo que falta en TecnoSur.
/// </summary>
public sealed partial class DevSeeder
{
    private const string PreventiveLaptop = "Mantenimiento preventivo de laptop";

    private sealed record SeedItem(string Code, string Name, string Category, ItemKind Kind, UnitOfMeasure Unit, bool Decimals,
        bool Charged, decimal Cost, decimal Price, decimal Min, string Icon, decimal Warehouse, string[] Serials);

    private static readonly SeedItem[] InventoryItems =
    [
        new("KNG-A400-480", "SSD Kingston A400 480 GB", "Almacenamiento", ItemKind.SparePart, UnitOfMeasure.Unit, false, false, 24m, 39m, 3, "hard-drive", 0, []),
        new("BAT-HT03XL", "Batería HP HT03XL", "Baterías", ItemKind.SparePart, UnitOfMeasure.Unit, false, false, 28m, 55m, 2, "battery", 3, []),
        new("PAN-156-30P", "Pantalla 15.6\" FHD 30 pines", "Pantallas", ItemKind.SparePart, UnitOfMeasure.Unit, false, false, 42m, 85m, 2, "monitor", 2, []),
        new("BIS-LEN-IP3", "Bisagra Lenovo IdeaPad 3", "Carcasas y bisagras", ItemKind.SparePart, UnitOfMeasure.Unit, false, false, 9m, 25m, 2, "laptop", 0, []),
        new("VEN-ASUS-VB15", "Ventilador Asus VivoBook 15", "Ventilación", ItemKind.SparePart, UnitOfMeasure.Unit, false, false, 8m, 22m, 2, "fan", 4, []),
        new("TPL-AX55", "Router TP-Link Archer AX55", "Redes", ItemKind.SparePart, UnitOfMeasure.Unit, false, false, 62m, 95m, 2, "router", 3,
            ["AX55-22K0911", "AX55-22K0912", "AX55-22K0913"]),
        new("RJ45-C6", "Conector RJ45 Cat 6", "Redes", ItemKind.Supply, UnitOfMeasure.Unit, false, true, 0.18m, 0.5m, 50, "plug", 180, []),
        new("UTP-C6", "Cable UTP Cat 6", "Redes", ItemKind.Supply, UnitOfMeasure.Meter, true, true, 0.35m, 0.9m, 100, "cable", 305, []),
        new("MX4", "Pasta térmica Arctic MX-4", "Limpieza y mantenimiento", ItemKind.Supply, UnitOfMeasure.Syringe, true, false, 9.5m, 0, 2, "thermometer", 3, []),
        new("ALC-ISO99", "Alcohol isopropílico 99 %", "Limpieza y mantenimiento", ItemKind.Supply, UnitOfMeasure.Liter, true, false, 12m, 0, 1, "droplet", 1.4m, []),
        new("LIM-CONT", "Limpiador de contactos", "Limpieza y mantenimiento", ItemKind.Supply, UnitOfMeasure.Can, true, false, 6.8m, 0, 2, "spray-can", 1, []),
    ];

    /// <summary>Kit ideal de cada técnico y lo que lleva hoy (para que «Mi kit» muestre faltantes).</summary>
    private static readonly (string Code, decimal Ideal, decimal Current)[] KitItems =
    [
        ("RJ45-C6", 40, 25), ("UTP-C6", 30, 10), ("MX4", 1, 0.5m), ("ALC-ISO99", 0.25m, 0), ("LIM-CONT", 0.5m, 0.5m),
    ];

    private async Task SeedMissingInventoryAsync(CancellationToken ct)
    {
        var company = await _db.Companies.FirstOrDefaultAsync(c => c.Slug == "ws-tecnosur", ct);
        if (company is null) return;
        if (await _db.ServiceRecipes.IgnoreQueryFilters().AnyAsync(r => r.CompanyId == company.Id, ct)) return;
        var central = await _db.Locations.FirstOrDefaultAsync(l => l.CompanyId == company.Id && l.Code == "b-central", ct);
        if (central is null) return;
        var at = DateTimeOffset.UtcNow.AddDays(-10);

        var existing = await _db.Products.Where(p => p.CompanyId == company.Id).ToDictionaryAsync(p => p.Code, ct);
        var products = new Dictionary<string, Product>();
        foreach (var item in InventoryItems)
        {
            if (!existing.TryGetValue(item.Code, out var product))
            {
                product = Product.Create(item.Code, item.Name, item.Category, "Intcomex Ecuador", item.Cost, item.Price, null,
                    item.Serials.Length > 0, item.Min);
                product.AssignCompany(company.Id);
                product.MarkCreated(at, null);
                _db.Products.Add(product);
                if (item.Warehouse > 0) SeedLevel(company.Id, product.Id, central.Id, item.Warehouse, item.Cost, item.Serials, at);
            }
            else
            {
                product.Update(product.Code, item.Name, item.Category, product.Supplier, product.Cost, product.CashPrice, product.CardPrice,
                    product.TracksSerial, item.Min);
            }
            Ensure(product.ConfigureItem(item.Kind, item.Unit, item.Decimals, item.Charged, item.Icon));
            products[item.Code] = product;
        }

        // Un kit por técnico (técnicos de taller y personal de campo), con su ideal y lo que lleva hoy.
        var technicians = await _db.Memberships.Where(m => m.CompanyId == company.Id && m.Status == MembershipStatus.Active &&
                                                           (m.Role == CompanyRole.Technician || m.Role == CompanyRole.FieldStaff))
            .Join(_db.Users, m => m.UserId, u => u.Id, (m, u) => new { u.Id, u.FullName, u.Email }).ToListAsync(ct);
        var vehicle = 1;
        foreach (var tech in technicians)
        {
            var code = "kit-" + tech.Email!.Split('@')[0];
            if (await _db.Locations.AnyAsync(l => l.CompanyId == company.Id && l.Code == code, ct)) continue;
            var kit = Location.Create(central.BranchId, $"Kit de {tech.FullName}", code, LocationType.TechnicianKit);
            kit.AssignCompany(company.Id);
            kit.AssignResponsible(tech.Id, $"Vehículo {vehicle++}");
            _db.Locations.Add(kit);
            foreach (var (itemCode, ideal, current) in KitItems)
            {
                var product = products[itemCode];
                _db.KitTargets.Add(KitTarget.Create(company.Id, kit.Id, product.Id, ideal));
                if (current > 0) SeedLevel(company.Id, product.Id, kit.Id, current, product.Cost, [], at);
            }
        }

        var recipe = ServiceRecipe.Create(company.Id, PreventiveLaptop);
        Ensure(recipe.Update(PreventiveLaptop,
            [(products["MX4"].Id, 0.25m), (products["ALC-ISO99"].Id, 0.08m), (products["LIM-CONT"].Id, 0.1m)]));
        _db.ServiceRecipes.Add(recipe);

        if (!await _db.InventorySettings.IgnoreQueryFilters().AnyAsync(s => s.CompanyId == company.Id, ct))
            _db.InventorySettings.Add(InventorySettings.Create(company.Id));

        // Herramientas: próximos mantenimientos de ejemplo.
        foreach (var tool in await _db.Tools.Where(t => t.CompanyId == company.Id).ToListAsync(ct))
            if (tool.NextMaintenanceOn is null && tool.Code is "HT-002" or "HT-003" or "HT-005")
                tool.Describe(tool.Code, tool.Name, tool.Type, tool.Location,
                    DateOnly.FromDateTime(DateTime.UtcNow).AddDays(tool.Code == "HT-005" ? 45 : 12));

        await _db.SaveChangesAsync(ct);
    }

    private void SeedLevel(Guid companyId, Guid productId, Guid locationId, decimal quantity, decimal cost, string[] serials, DateTimeOffset at)
    {
        var level = StockLevel.Create(companyId, productId, locationId);
        level.Add(quantity);
        _db.StockLevels.Add(level);
        foreach (var serial in serials) _db.SerialUnits.Add(SerialUnit.Create(companyId, productId, serial, locationId));
        _db.StockMovements.Add(StockMovement.Create(companyId, MovementType.Entry, productId, quantity, null, locationId,
            "Inventario inicial", "Carga inicial", cost, serials, at, null));
    }
}
