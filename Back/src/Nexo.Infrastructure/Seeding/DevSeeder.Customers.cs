using Microsoft.EntityFrameworkCore;
using Nexo.Domain.Customers;
using Nexo.Domain.Platform;

namespace Nexo.Infrastructure.Seeding;

/// <summary>Clasificaciones comerciales, notas y seguimientos de clientes del prototipo.</summary>
public sealed partial class DevSeeder
{
    private static readonly Dictionary<string, (CompanySize Size, string Relationship, CustomerSegment Segment)> Classifications = new()
    {
        ["0991234567001"] = (CompanySize.Medium, "Cliente final", CustomerSegment.Regular),
        ["0992765432001"] = (CompanySize.Large, "Distribuidor", CustomerSegment.Regular),
        ["0923456781"] = (CompanySize.None, "Cliente final", CustomerSegment.New),
        ["0990012345001"] = (CompanySize.Medium, "Cliente final", CustomerSegment.Regular),
        ["0912345670001"] = (CompanySize.Micro, "Distribuidor", CustomerSegment.Regular),
        ["0992233445001"] = (CompanySize.Small, "Cliente final", CustomerSegment.Inactive),
        ["0934567812"] = (CompanySize.None, "Cliente final", CustomerSegment.New),
        ["0991998877001"] = (CompanySize.Small, "Distribuidor", CustomerSegment.Regular),
        ["1791122334001"] = (CompanySize.Medium, "Cliente final", CustomerSegment.Regular),
        ["0190011223001"] = (CompanySize.Small, "Distribuidor", CustomerSegment.Regular),
        ["1712345678"] = (CompanySize.None, "Cliente final", CustomerSegment.New),
    };

    private void SeedCustomerData(Company company, IReadOnlyCollection<Customer> customers)
    {
        foreach (var customer in customers)
            if (Classifications.TryGetValue(customer.IdNumber, out var c))
                customer.Classify(customer.PersonType, c.Size, c.Relationship, c.Segment);

        Customer ById(string idNumber) => customers.First(c => c.IdNumber == idNumber);
        if (company.Slug == "ws-tecnosur")
        {
            ById("0991234567001").AddNote("Prefiere facturas consolidadas a fin de mes.", Named("Daniela Torres").Id, At("15/10/2026 11:00"));
            AddFollowUp(company, 101, ById("0992233445001"), "Recuperar cliente inactivo: ofrecer mantenimiento anual", "Daniela Torres", "05/12/2026", "Cliente inactivo", false);
            AddFollowUp(company, 102, ById("0991234567001"), "Enviar cotización de laboratorio de 30 equipos", "Daniela Torres", "04/12/2026", "Visita V-314", false);
            AddFollowUp(company, 103, ById("0991998877001"), "Enviar informe técnico del firewall", "Marco Vélez", "28/11/2026", "Visita V-305", false);
            AddFollowUp(company, 99, ById("0990012345001"), "Confirmar aprobación de presupuesto ST-1036", "Gabriela Suárez", "27/11/2026", "Servicio técnico", true);
        }
        else if (company.Slug == "ws-climatec")
        {
            AddFollowUp(company, 21, ById("0190011223001"), "Confirmar fecha de despacho del pedido PC-0071", "Verónica Pillajo", "03/12/2026", "Pedido", false);
        }
    }

    private void AddFollowUp(Company company, int number, Customer customer, string description, string responsible, string due, string origin, bool done)
    {
        var followUp = FollowUp.Create(company.Id, number, customer.Id, description, Named(responsible).Id, Day(due), origin);
        if (done) followUp.Complete(Named(responsible).Id, At(due + " 17:00"));
        _db.FollowUps.Add(followUp);
    }

    /// <summary>Bases cargadas antes del módulo de clientes: agrega clasificaciones, notas y seguimientos.</summary>
    private async Task SeedMissingCustomerDataAsync(CancellationToken ct)
    {
        if (await _db.FollowUps.AnyAsync(ct)) return;
        if (_users.Count == 0) foreach (var user in await _db.Users.ToListAsync(ct)) _users[user.Email!] = user;
        var companies = await _db.Companies.Where(c => c.Slug == "ws-tecnosur" || c.Slug == "ws-climatec").ToListAsync(ct);
        foreach (var company in companies)
        {
            var customers = await _db.Customers.Include(c => c.Notes).Where(c => c.CompanyId == company.Id).ToListAsync(ct);
            if (customers.Count > 0) SeedCustomerData(company, customers);
        }
        await _db.SaveChangesAsync(ct);
    }
}
