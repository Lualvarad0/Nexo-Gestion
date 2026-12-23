using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Service;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;

namespace Nexo.Application.Settings;

public sealed record ConfigType(Guid? Id, string Name, bool Global, bool Active, IntakeFieldDto[] Fields, Guid? Source = null);
public sealed record WorkshopConfiguration(WorkshopRules Rules, int DeliveryDays, int WarrantyDays, int Amber, int Red,
    bool AllowRepair, ConfigType[] Types, int Last)
{
    public static async Task<int> LastUsed(IAppDbContext db, Guid company, CancellationToken ct) =>
        await db.ServiceOrders.IgnoreQueryFilters(["SoftDelete"]).Where(o => o.CompanyId == company)
            .MaxAsync(o => (int?)o.Number, ct) ?? 0;

    public static async Task<WorkshopConfiguration> Read(IAppDbContext db, Guid company, TechnicalPreferences prefs, CancellationToken ct)
    {
        var last = await LastUsed(db, company, ct);
        var rules = prefs.Workshop ?? new WorkshopRules();
        var types = await db.EquipmentTypes.AsNoTracking().Where(t => t.CompanyId == null || t.CompanyId == company)
            .OrderBy(t => t.Sort).ThenBy(t => t.Name).ToArrayAsync(ct);
        var ids = types.Select(t => t.Id).ToArray();
        var fields = await db.EquipmentFields.AsNoTracking().Where(f => ids.Contains(f.EquipmentTypeId)).OrderBy(f => f.Sort).ToArrayAsync(ct);
        var catalog = types.Select(t => new ConfigType(t.Id, t.Name, t.CompanyId == null, t.Active,
            fields.Where(f => f.EquipmentTypeId == t.Id).Select(f => new IntakeFieldDto(f.Key, f.Label, f.Kind, f.Format,
                JsonSerializer.Deserialize<string[]>(f.OptionsJson) ?? [], f.Placeholder, f.Help, f.Required)).ToArray())).ToArray();
        return new(rules with { Next = Math.Max(last + 1, rules.Next) }, prefs.DefaultDeliveryDays, prefs.WarrantyDays,
            prefs.BoardAmberDays, prefs.BoardRedDays, prefs.RepairWithoutApproval, catalog, last);
    }

    public async Task<string?> Apply(IAppDbContext db, Company company, CancellationToken ct)
    {
        if (Rules == null || !Regex.IsMatch(Rules.Prefix ?? "", @"^[A-Z0-9-]{1,12}\z") ||
            Rules.Next is < 1 or > 999999999 || Rules.Next <= await LastUsed(db, company.Id, ct))
            return "Revisa el prefijo y elige un número mayor que la última orden.";
        if (Amber is < 1 or > 364 || Red <= Amber || Red > 365) return "El umbral rojo debe superar al ámbar.";
        if (DeliveryDays is < 0 or > 365 || WarrantyDays is < 0 or > 3650 || Rules.AbandonmentDays is < 1 or > 3650 ||
            Rules.StorageFee is < 0 or > 1000000 || Rules.MinimumDeposit is < 0 or > 1000000 ||
            Rules.DiagnosisFee is < 0 or > 1000000 || Rules.ChargeDiagnosis == true && Rules.DiagnosisFee == 0 ||
            Rules.RepairLimit is < 0 or > 1000000 || AllowRepair && Rules.RepairLimit == null)
            return "Revisa los plazos y los importes.";
        if (Types == null || Types.Length > 250) return "Revisa el catálogo.";
        var all = await db.EquipmentTypes.Where(t => t.CompanyId == null || t.CompanyId == company.Id).ToListAsync(ct);
        var own = all.Where(t => t.CompanyId.HasValue).ToDictionary(t => t.Id);
        foreach (var removed in own.Values.Where(t => !Types.Any(x => x.Id == t.Id)))
        {
            if (await db.ServiceIntakes.AnyAsync(i => i.EquipmentTypeId == removed.Id, ct))
                return "Este tipo ya tiene recepciones. Desactívalo para conservar el historial.";
            db.EquipmentTypes.Remove(removed);
        }
        var seen = new HashSet<Guid>();
        foreach (var t in Types)
        {
            if (t.Id is Guid tid && !seen.Add(tid)) return "Hay tipos repetidos.";
            if (t.Global)
            {
                if (!all.Any(a => a.CompanyId == null && a.Id == t.Id)) return "Tipo global desconocido.";
                continue;
            }
            if (string.IsNullOrWhiteSpace(t.Name) || t.Name.Length > 60 || t.Fields == null || t.Fields.Length > 24 ||
                t.Fields.Any(f => string.IsNullOrWhiteSpace(f.Etiqueta) || f.Etiqueta.Length > 120 ||
                string.IsNullOrWhiteSpace(f.Clave) || f.Clave.Length > 48 || !Enum.IsDefined(f.Tipo) ||
                f.Placeholder?.Length > 120 || f.Ayuda?.Length > 240 || f.Opciones == null || f.Opciones.Length > 100 ||
                f.Opciones.Any(o => string.IsNullOrWhiteSpace(o) || o.Length > 120) ||
                f.Tipo == IntakeFieldKind.Seleccion && f.Opciones.Length == 0) ||
                t.Fields.DistinctBy(f => f.Clave).Count() != t.Fields.Length) return "Revisa los nombres y las opciones de los campos.";
            EquipmentType entity;
            if (t.Id == null)
            {
                var template = all.FirstOrDefault(a => a.CompanyId == null && a.Id == t.Source);
                entity = EquipmentType.Create(Guid.CreateVersion7(), company.Id, "tipo_" + Guid.NewGuid().ToString("N"),
                    t.Name, template?.Icon ?? "device", all.Count + 1,
                    JsonSerializer.Deserialize<string[]>(template?.BrandsJson ?? "[]")!, JsonSerializer.Deserialize<string[]>(template?.AccessoriesJson ?? "[]")!,
                    JsonSerializer.Deserialize<string[]>(template?.DamageJson ?? "[]")!, JsonSerializer.Deserialize<string[]>(template?.ProblemsJson ?? "[]")!, template?.ModelPlaceholder);
                db.EquipmentTypes.Add(entity);
            }
            else if (own.TryGetValue(t.Id.Value, out var existing)) entity = existing;
            else return "No puedes editar un tipo global ni de otra empresa.";
            entity.Configure(t.Name, t.Active);
            var current = await db.EquipmentFields.Where(f => f.EquipmentTypeId == entity.Id).ToListAsync(ct);
            db.EquipmentFields.RemoveRange(current.Where(f => !t.Fields.Any(x => x.Clave == f.Key)));
            for (int i = 0; i < t.Fields.Length; i++)
            {
                var f = t.Fields[i];
                var previous = current.SingleOrDefault(x => x.Key == f.Clave);
                if (previous != null && previous.Kind == IntakeFieldKind.Secreto && f.Tipo != IntakeFieldKind.Secreto)
                    return "Una clave existente debe conservar el cifrado.";
                var field = EquipmentField.Create(previous?.Id ?? Guid.CreateVersion7(), entity.Id, f.Clave, f.Etiqueta.Trim(),
                    f.Tipo, i + 1, f.Opciones, f.Formato, f.Ayuda, f.Placeholder, f.Obligatorio);
                if (previous == null) db.EquipmentFields.Add(field);
                else db.EquipmentFields.Entry(previous).CurrentValues.SetValues(field);
            }
        }
        company.SetTechnicalPreferences(company.ReadTechnicalPreferences() with
        {
            Workshop = Rules, DefaultDeliveryDays = DeliveryDays, WarrantyDays = WarrantyDays,
            BoardAmberDays = Amber, BoardRedDays = Red, RepairWithoutApproval = AllowRepair
        });
        return null;
    }
}
