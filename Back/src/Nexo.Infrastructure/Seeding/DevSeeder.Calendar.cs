using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Nexo.Domain.Calendar;
using Nexo.Domain.Customers;
using Nexo.Domain.Platform;

namespace Nexo.Infrastructure.Seeding;

/// <summary>Reuniones, eventos fijos y festivos del prototipo.</summary>
public sealed partial class DevSeeder
{
    private void SeedCalendar(Company company, IReadOnlyCollection<Customer> customers, IReadOnlyCollection<Branch> branches)
    {
        Guid B(string code) => branches.First(b => b.Code == code).Id;
        var n = 0;
        void Add(string title, EventType type, string date, string start, string end, string responsible, string[] participants, Guid? branch = null,
            Guid? customer = null, string? resource = null, string? platform = null, string? link = null, string? address = null, string? city = null,
            string? reference = null, (string, string)[]? guests = null)
        {
            var allDay = type == EventType.Holiday || start == "00:00";
            var e = CalendarEvent.Create(company.Id, ++n, new EventDetails(title, type, Day(date), TimeOnly.Parse(start, CultureInfo.InvariantCulture),
                TimeOnly.Parse(end, CultureInfo.InvariantCulture), allDay, Named(responsible).Id, [.. participants.Select(p => Named(p).Id)], guests ?? [],
                branch, customer, resource, platform, link, address, city, reference, null)).Value;
            e.MarkCreated(At("25/11/2026 09:00"), Named(responsible).Id);
            _db.CalendarEvents.Add(e);
        }

        if (company.Slug == "ws-tecnosur")
        {
            Add("Comité semanal de ventas", EventType.VirtualMeeting, "01/12/2026", "15:00", "16:00", "Daniela Torres",
                ["Kevin Jaramillo", "Gabriela Suárez", "Carla Mendoza"], B("gye"), platform: "Google Meet", link: "https://meet.google.com/tsx-qmvn-pke");
            Add("Revisión de garantías Epson", EventType.InPersonMeeting, "02/12/2026", "09:00", "10:00", "Luis Chiriboga", ["Marco Vélez", "Andrea Bajaña"],
                B("gye"), resource: "Sala de reuniones Matriz", address: "Av. 9 de Octubre 820 y García Avilés", city: "Guayaquil", reference: "Segundo piso, sala 2");
            Add("Propuesta de mantenimiento anual", EventType.VirtualMeeting, "03/12/2026", "11:00", "12:00", "Carla Mendoza", ["Andrea Bajaña"], B("sam"),
                customers.First(c => c.IdNumber == "0990012345001").Id, platform: "Microsoft Teams", link: "https://teams.microsoft.com/l/meetup-join/19%3ameeting_ts1203",
                guests: [("Dr. Ernesto Vera", "sistemas@santalucia.med.ec")]);
            Add("Planificación de la toma física anual", EventType.InternalMeeting, "04/12/2026", "16:00", "17:00", "Pedro Loor",
                ["Carla Mendoza", "Ricardo Espinoza"], B("gye"), resource: "Sala de reuniones Matriz");
            Add("Reunión general de personal", EventType.CompanyEvent, "07/12/2026", "08:00", "09:00", "Carla Mendoza", []);
            Add("Capacitación de nuevos productos Lenovo", EventType.InPersonMeeting, "10/12/2026", "14:00", "16:00", "Daniela Torres",
                ["Kevin Jaramillo", "Gabriela Suárez"], B("gye"), address: "Av. 9 de Octubre 820 y García Avilés", city: "Guayaquil", reference: "Tienda Centro");
            Add("Toma física anual — tiendas cerradas", EventType.CompanyEvent, "31/12/2026", "00:00", "23:59", "Pedro Loor", []);
        }
        else if (company.Slug == "ws-climatec")
        {
            Add("Coordinación de instalaciones Cuenca", EventType.VirtualMeeting, "02/12/2026", "08:00", "08:45", "Carla Mendoza", ["Esteban Guamán"], B("cue"),
                platform: "Zoom", link: "https://zoom.us/j/8812045531");
            Add("Mantenimiento de flota — vehículos fuera de servicio", EventType.CompanyEvent, "05/12/2026", "00:00", "23:59", "Jorge Paredes", []);
        }
    }

    /// <summary>Bases cargadas antes del módulo de calendario: agrega los eventos de ejemplo.</summary>
    private async Task SeedMissingCalendarAsync(CancellationToken ct)
    {
        if (await _db.CalendarEvents.AnyAsync(ct)) return;
        if (_users.Count == 0) foreach (var user in await _db.Users.ToListAsync(ct)) _users[user.Email!] = user;
        foreach (var company in await _db.Companies.Where(c => c.Slug == "ws-tecnosur" || c.Slug == "ws-climatec").ToListAsync(ct))
        {
            var customers = await _db.Customers.Where(c => c.CompanyId == company.Id).ToListAsync(ct);
            var branches = await _db.Branches.Where(b => b.CompanyId == company.Id).ToListAsync(ct);
            if (customers.Count > 0) SeedCalendar(company, customers, branches);
        }
        await _db.SaveChangesAsync(ct);
    }
}
