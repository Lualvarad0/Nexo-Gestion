using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Visits;
using Nexo.Domain.Customers;
using Nexo.Domain.Platform;
using Nexo.Domain.Visits;

namespace Nexo.Infrastructure.Seeding;

/// <summary>Visitas a clientes del prototipo.</summary>
public sealed partial class DevSeeder
{
    private void SeedVisits(Company company, IReadOnlyCollection<Customer> customers)
    {
        Guid C(string idNumber) => customers.First(c => c.IdNumber == idNumber).Id;
        if (company.Slug == "ws-tecnosur")
        {
            AddVisit(company, 311, C("0992765432001"), "Vía a Daule km 26", "Daule", "Instalación de red y 4 puntos de acceso", "Byron Alvarado", "01/12/2026 09:00", "started");
            AddVisit(company, 312, C("0934567812"), "Recinto Los Lojas, vía principal", "Daule", "Revisión de impresora en domicilio", "Byron Alvarado", "01/12/2026 11:30");
            AddVisit(company, 313, C("0990012345001"), "Km 1.5 vía Samborondón", "Samborondón", "Mantenimiento preventivo de 12 equipos", "Andrea Bajaña", "01/12/2026 14:00");
            AddVisit(company, 314, C("0991234567001"), "Av. Juan Tanca Marengo km 2.5", "Guayaquil", "Levantamiento para laboratorio de cómputo", "Daniela Torres", "02/12/2026 10:00");
            var v309 = AddVisit(company, 309, C("0912345670001"), "Calle Pedro Carbo y Bolívar", "Daule", "Cobro y entrega de repuestos", "Byron Alvarado", "28/11/2026 16:00");
            v309.SaveProgress("Cliente no se encontraba.", "Reagendar 03/12/2026", null, At("28/11/2026 16:30"), Named("Byron Alvarado").Id);
            v309.Reschedule(Day("03/12/2026"), new TimeOnly(16, 0), "Cliente no se encontraba", At("28/11/2026 16:35"), Named("Byron Alvarado").Id);
            var v305 = AddVisit(company, 305, C("0991998877001"), "Cdla. Kennedy Norte", "Guayaquil", "Configuración de firewall", "Marco Vélez", "26/11/2026 09:30", "started");
            v305.Complete("Firewall configurado; VPN para 6 usuarios.", "Enviar informe", null, At("26/11/2026 12:10"), Named("Marco Vélez").Id);
            AddVisit(company, 315, C("0923456781"), "Cdla. Alborada 7ma etapa", "Guayaquil", "Instalación de impresora y red doméstica", "Byron Alvarado", "03/12/2026 15:00");
        }
        else if (company.Slug == "ws-climatec")
        {
            AddVisit(company, 88, C("1791122334001"), "Av. Interoceánica km 12", "Quito", "Mantenimiento trimestral 24 equipos", "Esteban Guamán", "01/12/2026 08:30", "started");
            AddVisit(company, 89, C("1712345678"), "Cumbayá, Urb. Jardines del Este", "Quito", "Instalación split 12.000 BTU", "Esteban Guamán", "02/12/2026 10:00");
        }
    }

    private Visit AddVisit(Company company, int number, Guid customer, string address, string city, string reason, string assignee, string at,
        string? state = null)
    {
        var when = DateTime.ParseExact(at, "dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        var visit = Visit.Create(company.Id, number, customer, address, city, EcuadorProvinces.ForCity(city) ?? "", reason, Named(assignee).Id,
            DateOnly.FromDateTime(when), TimeOnly.FromDateTime(when)).Value;
        visit.MarkCreated(At(at).AddDays(-3), Named(assignee).Id);
        if (state == "started") visit.Start(At(at));
        _db.Visits.Add(visit);
        return visit;
    }

    /// <summary>Bases cargadas antes del módulo de visitas: agrega las visitas de ejemplo.</summary>
    private async Task SeedMissingVisitsAsync(CancellationToken ct)
    {
        if (await _db.Visits.AnyAsync(ct)) return;
        if (_users.Count == 0) foreach (var user in await _db.Users.ToListAsync(ct)) _users[user.Email!] = user;
        foreach (var company in await _db.Companies.Where(c => c.Slug == "ws-tecnosur" || c.Slug == "ws-climatec").ToListAsync(ct))
        {
            var customers = await _db.Customers.Where(c => c.CompanyId == company.Id).ToListAsync(ct);
            if (customers.Any(c => c.IdNumber is "0923456781" or "1712345678")) SeedVisits(company, customers);
        }
        await _db.SaveChangesAsync(ct);
    }
}
