using Microsoft.EntityFrameworkCore;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Domain.Team;

namespace Nexo.Infrastructure.Seeding;

/// <summary>Equipos de trabajo y responsables directos del prototipo (organigrama).</summary>
public sealed partial class DevSeeder
{
    private void SeedTeams(Company company, IReadOnlyCollection<Branch> branches, IReadOnlyCollection<CompanyMembership> memberships)
    {
        Guid B(string code) => branches.First(b => b.Code == code).Id;
        void Team(string name, string branch, string supervisor, string[] members) =>
            _db.Teams.Add(WorkTeam.Create(company.Id, name, B(branch), Named(supervisor).Id, members.Select(m => Named(m).Id)).Value);
        void Boss(string person, string boss)
        {
            var m = memberships.FirstOrDefault(x => x.UserId == Named(person).Id && x.CompanyId == company.Id);
            m?.Assign(m.BranchIds, Named(boss).Id, m.JobTitle);
        }

        if (company.Slug == "ws-tecnosur")
        {
            Team("Dirección", "gye", "Hernán Mendoza", ["Carla Mendoza", "Ricardo Espinoza"]);
            Team("Ventas Matriz", "gye", "Daniela Torres", ["Kevin Jaramillo"]);
            Team("Ventas Samborondón", "sam", "Daniela Torres", ["Gabriela Suárez"]);
            Team("Servicio técnico", "gye", "Luis Chiriboga", ["Marco Vélez", "Andrea Bajaña"]);
            Team("Campo", "dau", "Luis Chiriboga", ["Andrea Bajaña", "Byron Alvarado"]);
            Boss("Carla Mendoza", "Hernán Mendoza");
            Boss("Ricardo Espinoza", "Carla Mendoza");
            Boss("Daniela Torres", "Ricardo Espinoza");
            Boss("Kevin Jaramillo", "Daniela Torres");
            Boss("Gabriela Suárez", "Daniela Torres");
            Boss("Luis Chiriboga", "Ricardo Espinoza");
            Boss("Marco Vélez", "Luis Chiriboga");
            Boss("Andrea Bajaña", "Luis Chiriboga");
            Boss("Byron Alvarado", "Luis Chiriboga");
            Boss("Pedro Loor", "Ricardo Espinoza");
        }
        else if (company.Slug == "ws-climatec")
        {
            Team("Instalaciones Cuenca", "cue", "Carla Mendoza", ["Esteban Guamán"]);
            Team("Ventas Quito", "uio", "Jorge Paredes", ["Verónica Pillajo"]);
            Boss("Esteban Guamán", "Carla Mendoza");
            Boss("Verónica Pillajo", "Jorge Paredes");
        }
    }

    /// <summary>Bases cargadas antes del módulo de equipo: agrega equipos y responsables directos.</summary>
    private async Task SeedMissingTeamsAsync(CancellationToken ct)
    {
        if (await _db.Teams.AnyAsync(ct)) return;
        if (_users.Count == 0) foreach (var user in await _db.Users.ToListAsync(ct)) _users[user.Email!] = user;
        foreach (var company in await _db.Companies.Where(c => c.Slug == "ws-tecnosur" || c.Slug == "ws-climatec").ToListAsync(ct))
        {
            var branches = await _db.Branches.Where(b => b.CompanyId == company.Id).ToListAsync(ct);
            var memberships = await _db.Memberships.Where(m => m.CompanyId == company.Id).ToListAsync(ct);
            if (branches.Count > 0 && memberships.Count > 0) SeedTeams(company, branches, memberships);
        }
        await _db.SaveChangesAsync(ct);
    }
}
