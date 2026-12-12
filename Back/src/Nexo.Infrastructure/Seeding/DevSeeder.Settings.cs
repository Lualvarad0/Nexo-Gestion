using Microsoft.EntityFrameworkCore;
using Nexo.Domain.Platform;

namespace Nexo.Infrastructure.Seeding;

/// <summary>Datos de configuración de ejemplo: dirección y fundación de la empresa y cumpleaños del personal.</summary>
public sealed partial class DevSeeder
{
    private async Task SeedMissingSettingsAsync(bool development, CancellationToken ct)
    {
        var tecnosur = await _db.Companies.FirstOrDefaultAsync(c => c.Slug == "ws-tecnosur", ct);
        if (tecnosur is null) return;
        var preferences = tecnosur.ReadTechnicalPreferences();
        if (development && preferences.Activity is null)
        {
            tecnosur.SetTechnicalPreferences(preferences with { Activity = BusinessActivity.TechnicalService });
            await _db.SaveChangesAsync(ct);
        }
        if (tecnosur.FoundedOn is not null) return;
        tecnosur.UpdateIdentity(tecnosur.Name, tecnosur.LegalName, tecnosur.TaxId ?? "0992345678001", "Av. 9 de Octubre 820 y García Avilés",
            tecnosur.City ?? "Guayaquil", tecnosur.Phone ?? "04 256 1200", tecnosur.ContactEmail, new DateOnly(2014, 12, 5), tecnosur.LogoInitials,
            tecnosur.LogoBackground);
        var climatec = await _db.Companies.FirstOrDefaultAsync(c => c.Slug == "ws-climatec", ct);
        climatec?.UpdateIdentity(climatec.Name, climatec.LegalName, climatec.TaxId ?? "1792233445001", "Av. Eloy Alfaro N35-120", climatec.City ?? "Quito",
            climatec.Phone ?? "02 245 8800", climatec.ContactEmail, new DateOnly(2018, 3, 14), climatec.LogoInitials, climatec.LogoBackground);

        var birthdays = new Dictionary<string, DateOnly>
        {
            ["kjaramillo@tecnosur.ec"] = new(1996, 12, 4),
            ["mvelez@tecnosur.ec"] = new(1991, 12, 10),
            ["dtorres@tecnosur.ec"] = new(1988, 1, 22),
            ["abajana@tecnosur.ec"] = new(1994, 12, 18),
            ["hmendoza@tecnosur.ec"] = new(1975, 6, 30),
        };
        foreach (var user in await _db.Users.Where(u => birthdays.Keys.Contains(u.Email!)).ToListAsync(ct))
            user.BirthDate ??= birthdays[user.Email!];
        await _db.SaveChangesAsync(ct);
    }
}
