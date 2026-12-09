using Microsoft.EntityFrameworkCore;
using Nexo.Domain.Customers;
using Nexo.Domain.Platform;
using Nexo.Domain.Sales;

namespace Nexo.Infrastructure.Seeding;

/// <summary>Ventas y cobros del prototipo. Las existencias de ejemplo ya descuentan estas ventas: no generan movimientos nuevos.</summary>
public sealed partial class DevSeeder
{
    private void SeedSales(Company company, Dictionary<string, Guid> products, IReadOnlyCollection<Customer> customers)
    {
        Guid C(string idNumber) => customers.First(c => c.IdNumber == idNumber).Id;
        if (company.Slug == "ws-tecnosur")
        {
            AddSale(company, "001", "002", 4521, C("0923456781"), "t-centro", "Tarjeta", "01/12/2026 10:15", "Kevin Jaramillo",
                [(products["LEN-E14G5"], 1, 899.94m)], 899.94m, false);
            AddSale(company, "001", "002", 4520, C("0992765432001"), "b-central", "Transferencia", "01/12/2026 09:40", "Daniela Torres",
                [(products["TPL-C6"], 10, 54m), (products["TPL-SG108"], 4, 31m)], 300m, true);
            AddSale(company, "001", "002", 4519, C("0991234567001"), "t-centro", "Crédito 30 días", "30/11/2026 16:20", "Kevin Jaramillo",
                [(products["SAM-S24C"], 4, 139m), (products["LOG-M170"], 4, 14m)], 0m, false);
            AddSale(company, "002", "001", 1877, C("0990012345001"), "t-sam", "Contado", "29/11/2026 11:05", "Gabriela Suárez",
                [(products["FRZ-NT751"], 2, 72m)], 144m, false);
            AddSale(company, "001", "002", 4512, C("0934567812"), "t-centro", "Tarjeta", "27/11/2026 17:30", "Kevin Jaramillo",
                [(products["EPS-L3250"], 1, 229m)], 109m, false);
            AddSale(company, "003", "001", 642, C("0912345670001"), "t-dau", "Crédito 15 días", "25/11/2026 12:00", "Byron Alvarado",
                [(products["KNG-A400-480"], 10, 39m), (products["KNG-D4-8G"], 6, 29m)], 24m, false);
            AddSale(company, "001", "002", 4490, C("0991998877001"), "b-central", "Transferencia", "22/11/2026 10:00", "Daniela Torres",
                [(products["TPL-C6"], 20, 54m)], 1080m, false);
            AddSale(company, "001", "002", 4401, C("0991234567001"), "t-centro", "Crédito 30 días", "28/10/2026 15:00", "Kevin Jaramillo",
                [(products["LEN-E14G5"], 2, 849m)], 0m, false);
        }
        else if (company.Slug == "ws-climatec")
        {
            AddSale(company, "001", "001", 2210, C("1712345678"), "t-uio", "Tarjeta", "29/11/2026 12:30", "Verónica Pillajo",
                [(products["LG-S12ET"], 1, 603.14m)], 603.14m, false);
            AddSale(company, "001", "001", 2204, C("1791122334001"), "b-uio", "Crédito 30 días", "26/11/2026 09:30", "Verónica Pillajo",
                [(products["LG-S18ET"], 4, 769m), (products["R410A-11"], 2, 95m)], 66m, false);
        }
    }

    private void AddSale(Company company, string establishment, string point, int sequence, Guid customer, string location, string method,
        string at, string seller, (Guid Product, int Quantity, decimal Price)[] lines, decimal paid, bool pendingPickup)
    {
        var soldAt = At(at);
        var by = Named(seller).Id;
        var sale = Sale.Create(company.Id, establishment, point, sequence, customer, _locations[location].Id, method, soldAt,
            DateOnly.FromDateTime(soldAt.ToOffset(TimeSpan.FromHours(-5)).DateTime), by, null,
            lines.Select(l => (l.Product, l.Quantity, l.Price, (IReadOnlyCollection<string>)[]))).Value;
        sale.MarkCreated(soldAt, by);
        if (paid > 0)
            sale.AddPayment(paid, Sale.CreditDays(method) is not null ? "Transferencia" : method, soldAt.AddMinutes(5), by);
        if (pendingPickup) sale.LeavePendingPickup(null);
        _db.Sales.Add(sale);
    }

    /// <summary>Bases cargadas antes del módulo de ventas: agrega las ventas de ejemplo.</summary>
    private async Task SeedMissingSalesAsync(CancellationToken ct)
    {
        if (await _db.Sales.AnyAsync(ct)) return;
        if (_users.Count == 0) foreach (var user in await _db.Users.ToListAsync(ct)) _users[user.Email!] = user;
        foreach (var company in await _db.Companies.Where(c => c.Slug == "ws-tecnosur" || c.Slug == "ws-climatec").ToListAsync(ct))
        {
            foreach (var location in await _db.Locations.Where(l => l.CompanyId == company.Id).ToListAsync(ct)) _locations[location.Code] = location;
            var products = await _db.Products.Where(p => p.CompanyId == company.Id).ToDictionaryAsync(p => p.Code, p => p.Id, ct);
            var customers = await _db.Customers.Where(c => c.CompanyId == company.Id).ToListAsync(ct);
            if (products.ContainsKey(company.Slug == "ws-tecnosur" ? "TPL-SG108" : "R410A-11")) SeedSales(company, products, customers);
        }
        await _db.SaveChangesAsync(ct);
    }
}
