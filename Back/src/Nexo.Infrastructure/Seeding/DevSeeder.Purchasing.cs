using Microsoft.EntityFrameworkCore;
using Nexo.Domain.Customers;
using Nexo.Domain.Orders;
using Nexo.Domain.Platform;
using Nexo.Domain.Purchasing;

namespace Nexo.Infrastructure.Seeding;

/// <summary>Proveedores, órdenes de compra, recepciones y pedidos de clientes del prototipo.</summary>
public sealed partial class DevSeeder
{
    private void SeedPurchasing(Company company, Dictionary<string, Guid> products, IReadOnlyCollection<Customer> customers)
    {
        Customer ByIdNumber(string id) => customers.First(c => c.IdNumber == id);
        if (company.Slug == "ws-tecnosur")
        {
            var intcomex = AddSupplier(company, "Intcomex Ecuador", "0991234000001", "Andrés Paz", "apaz@intcomex.ec", "Crédito 30 días");
            var tecnomega = AddSupplier(company, "Tecnomega", "0990011122001", "María Luna", "ventas@tecnomega.ec", "Crédito 15 días");
            var maxtel = AddSupplier(company, "Distribuidora Maxtel", "0992221133001", "Raúl Ortiz", "rortiz@maxtel.ec", "Contado");
            var cartimex = AddSupplier(company, "Grupo Cartimex", "0990005566001", "Lucía Vera", "lvera@cartimex.ec", "Crédito 30 días");
            var central = _locations["b-central"].Id;
            var pedro = Named("Pedro Loor").Id;

            AddPurchaseOrder(company, 118, intcomex, central, "20/11/2026", "03/12/2026", true, [(products["LEN-E14G5"], 6, 612m), (products["KNG-A400-480"], 30, 24m)]);
            var po115 = AddPurchaseOrder(company, 115, tecnomega, central, "12/11/2026", "26/11/2026", true, [(products["EPS-L3250"], 10, 158m), (products["LOG-M170"], 50, 7.5m)]);
            var po112 = AddPurchaseOrder(company, 112, cartimex, central, "04/11/2026", "14/11/2026", true, [(products["SAM-S24C"], 8, 96m)]);
            AddPurchaseOrder(company, 120, maxtel, central, "30/11/2026", null, false, [(products["TPL-SG108"], 10, 19m)]);

            AddReception(company, 231, po112, central, "14/11/2026 10:30", pedro, [(products["SAM-S24C"], 8, ["ZQ0R7HBX1", "ZQ0R7HBX2", "ZQ0R7HBX3"])]);
            AddReception(company, 229, po115, central, "27/11/2026 15:10", pedro, [(products["EPS-L3250"], 4, ["X8YT004512", "X8YT004513"]), (products["LOG-M170"], 50, [])]);

            var kevin = Named("Kevin Jaramillo").Id;
            AddCustomerOrder(company, 391, ByIdNumber("0991234567001"), "10/12/2026", "25/11/2026 10:00", [(products["LEN-E14G5"], 8, 849m, 8), (products["SAM-S24C"], 8, 139m, 0)], 3000m, kevin, null);
            AddCustomerOrder(company, 388, ByIdNumber("0992765432001"), "05/12/2026", "24/11/2026 11:00", [(products["TPL-C6"], 30, 54m, 30)], 1620m, Named("Daniela Torres").Id, "03/12/2026");
            AddCustomerOrder(company, 384, ByIdNumber("0990012345001"), "28/11/2026", "18/11/2026 09:00", [(products["FRZ-NT751"], 3, 72m, 1), (products["KNG-A400-480"], 6, 39m, 0)], 0m, kevin, null);
        }
        else if (company.Slug == "ws-climatec")
        {
            AddSupplier(company, "LG Electronics Ecuador", "1790012345001", "Paúl Ruiz", "b2b@lg.ec", "Crédito 45 días");
            AddSupplier(company, "Frío Total", "1791122000001", "Ana Pozo", "ventas@friototal.ec", "Contado");
            AddSupplier(company, "Refriandes", "1790099887001", "Iván Mora", "imora@refriandes.ec", "Crédito 15 días");
            AddCustomerOrder(company, 71, ByIdNumber("0190011223001"), "08/12/2026", "01/12/2026 08:05", [(products["LG-S12ET"], 6, 569m, 3)], 1500m, Named("Verónica Pillajo").Id, null);
        }
    }

    private Supplier AddSupplier(Company company, string name, string taxId, string contact, string email, string terms)
    {
        var supplier = Supplier.Create(name);
        supplier.Update(name, taxId, contact, email, null, terms);
        supplier.AssignCompany(company.Id);
        _db.Suppliers.Add(supplier);
        return supplier;
    }

    private PurchaseOrder AddPurchaseOrder(Company company, int number, Supplier supplier, Guid location, string created, string? expected, bool sent,
        (Guid Product, int Quantity, decimal Cost)[] lines)
    {
        var order = PurchaseOrder.Create(company.Id, 2026, number, supplier.Id, location, expected is null ? null : Day(expected), null, lines).Value;
        order.MarkCreated(At(created + " 09:00"), Named("Pedro Loor").Id);
        if (sent) order.Send(At(created + " 09:30"));
        _db.PurchaseOrders.Add(order);
        return order;
    }

    /// <summary>Recepciones históricas: las existencias de ejemplo ya las incluyen, por eso no generan movimientos nuevos.</summary>
    private void AddReception(Company company, int number, PurchaseOrder order, Guid location, string at, Guid by, (Guid Product, int Quantity, string[] Serials)[] lines)
    {
        var reception = Reception.Create(company.Id, number, order.Id, location, At(at), by, null);
        foreach (var (product, quantity, serials) in lines)
        {
            order.Receive(product, quantity);
            reception.AddLine(product, quantity, serials);
        }
        _db.Receptions.Add(reception);
    }

    private void AddCustomerOrder(Company company, int number, Customer customer, string required, string created,
        (Guid Product, int Quantity, decimal Price, int Reserved)[] lines, decimal paid, Guid by, string? scheduled)
    {
        var order = CustomerOrder.Create(company.Id, number, customer.Id, Day(required), null, lines).Value;
        order.MarkCreated(At(created), by);
        if (paid > 0) order.AddPayment(paid, "Transferencia", At(created).AddHours(1), by);
        if (scheduled is not null) order.MarkReady(Day(scheduled));
        _db.CustomerOrders.Add(order);
    }

    /// <summary>Bases cargadas antes del módulo de compras: agrega proveedores, órdenes y pedidos de ejemplo.</summary>
    private async Task SeedMissingPurchasingAsync(CancellationToken ct)
    {
        if (await _db.Suppliers.AnyAsync(ct)) return;
        if (_users.Count == 0) foreach (var user in await _db.Users.ToListAsync(ct)) _users[user.Email!] = user;
        foreach (var company in await _db.Companies.Where(c => c.Slug == "ws-tecnosur" || c.Slug == "ws-climatec").ToListAsync(ct))
        {
            foreach (var location in await _db.Locations.Where(l => l.CompanyId == company.Id).ToListAsync(ct)) _locations[location.Code] = location;
            var products = await _db.Products.Where(p => p.CompanyId == company.Id).ToDictionaryAsync(p => p.Code, p => p.Id, ct);
            var customers = await _db.Customers.Where(c => c.CompanyId == company.Id).ToListAsync(ct);
            if (products.ContainsKey(company.Slug == "ws-tecnosur" ? "TPL-SG108" : "LG-S12ET")) SeedPurchasing(company, products, customers);
        }
        await _db.SaveChangesAsync(ct);
    }
}
