using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;

namespace Nexo.Application.Visits;

public sealed record OnSiteField(string Clave, string Etiqueta, string Tipo, string[] Opciones, int Orden);
public sealed record OnSiteType(string Codigo, string Nombre, string Descripcion, string Icono, int DuracionSugeridaMin,
    OnSiteField[] Campos, decimal? ManoDeObra = null);
public sealed record OnSiteTypeRow(OnSiteType Tipo, OnSiteMaterial[] Materiales);

public sealed partial class FieldVisits
{
    private static readonly OnSiteType[] InitialTypes =
    [
        new("instalacion_red", "Instalación de red", "Router, WiFi, cableado", "router", 90,
        [
            new("Proveedor", "Proveedor de internet", "seleccion", ["Netlife", "CNT", "Claro", "Xtrim", "Puntonet", "Otro"], 1),
            new("Conexión", "Tipo de conexión", "seleccion", ["Fibra óptica", "Cable coaxial", "ADSL", "Antena"], 2),
            new("Puntos de red", "Puntos de red", "numero", [], 3),
            new("Metros de cable", "Metros de cable aprox.", "numero", [], 4),
        ]),
        new("mantenimiento", "Mantenimiento", "Limpieza y revisión de equipos", "wrench", 120,
        [
            new("Número de equipos", "Número de equipos", "numero", [], 1),
            new("Tipo de equipos", "Tipo de equipos", "seleccion", ["Computadoras de escritorio", "Laptops", "Impresoras", "Mixto"], 2),
        ]),
        new("retiro_entrega", "Retiro o entrega", "Llevar o traer un equipo", "truck", 30, []),
        new("revision_cotizacion", "Revisión para cotizar", "Evaluar antes de presupuestar", "clipboard", 60, []),
    ];

    private async Task<OnSiteType[]> ReadOnSiteTypes(CancellationToken ct)
    {
        var prefs = (await Company(ct)).ReadTechnicalPreferences();
        return prefs.OnSiteTypesJson is { } json ? JsonSerializer.Deserialize<OnSiteType[]>(json) ?? InitialTypes : InitialTypes;
    }

    public async Task<Result<IReadOnlyList<OnSiteTypeRow>>> OnSiteTypes(CancellationToken ct)
    {
        if (!Active || user.Role is not { } role || !RolePermissions.Has(role, Module.Service, PermissionAction.Create)) return Forbidden;
        var types = await ReadOnSiteTypes(ct);
        var codes = types.SelectMany(t => new[] { t.Codigo, t.Nombre }).ToArray();
        var recipes = await db.ServiceRecipes.AsNoTracking().Include(r => r.Lines).Where(r => codes.Contains(r.ServiceType)).ToListAsync(ct);
        return Result.Success<IReadOnlyList<OnSiteTypeRow>>(types.Select(type =>
        {
            var recipe = recipes.FirstOrDefault(r => r.ServiceType == type.Codigo) ??
                recipes.FirstOrDefault(r => r.ServiceType == type.Nombre);
            return new OnSiteTypeRow(type, recipe?.Lines.Select(line => new OnSiteMaterial(line.ProductId, line.Quantity)).ToArray() ?? []);
        }).ToArray());
    }

    public async Task<Result<IReadOnlyList<OnSiteType>>> SetOnSiteTypes(OnSiteType[] types, CancellationToken ct)
    {
        if (!Active || user.Role is not (CompanyRole.CompanyOwner or CompanyRole.CompanyAdmin)) return Forbidden;
        if (types is not { Length: >= 1 and <= 12 } || types.Select(t => t.Codigo).Distinct().Count() != types.Length ||
            types.Any(t => t.Codigo?.Length is not (>= 2 and <= 40) || t.Nombre?.Length is not (>= 2 and <= 80) ||
                t.Descripcion?.Length > 100 || t.DuracionSugeridaMin is < 30 or > 180 || t.ManoDeObra is < 0 ||
                t.Campos is not { Length: <= 12 } || t.Campos.Select(f => f.Clave).Distinct().Count() != t.Campos.Length ||
                t.Campos.Any(f => f.Clave?.Length is not (>= 1 and <= 50) || f.Etiqueta?.Length is not (>= 1 and <= 80) ||
                    f.Tipo is not ("texto" or "numero" or "seleccion") || f.Opciones is null || f.Opciones.Length > 25)))
            return Error.Validation("visit.types", "Revisa los códigos, duración y campos del catálogo.");
        var company = await Company(ct);
        company.SetTechnicalPreferences(company.ReadTechnicalPreferences() with { OnSiteTypesJson = JsonSerializer.Serialize(types) });
        await db.SaveChangesAsync(ct);
        return Result.Success<IReadOnlyList<OnSiteType>>(types);
    }
}
