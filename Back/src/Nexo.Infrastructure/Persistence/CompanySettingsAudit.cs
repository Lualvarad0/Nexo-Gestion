using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;

namespace Nexo.Infrastructure.Persistence;

/// <summary>Compara la ficha de la empresa antes y después de guardarla y arma el registro de auditoría.</summary>
internal static class CompanySettingsAudit
{
    private static readonly Dictionary<string, string> Fields = new()
    {
        [nameof(Company.Name)] = "Nombre comercial",
        [nameof(Company.LegalName)] = "Razón social",
        [nameof(Company.TaxId)] = "RUC",
        [nameof(Company.City)] = "Ciudad",
        [nameof(Company.Phone)] = "Teléfono",
        [nameof(Company.ContactEmail)] = "Correo de contacto",
        [nameof(Company.TimeZone)] = "Zona horaria",
        [nameof(Company.Currency)] = "Moneda",
        [nameof(Company.CardSurchargePercent)] = "Recargo con tarjeta (%)",
        [nameof(Company.MetaMensual)] = "Meta mensual",
    };

    private static readonly Dictionary<string, string> SectionNames = new()
    {
        ["ServiceVat"] = "impuestos", ["PaymentMethods"] = "formas de cobro", ["Sales"] = "ventas", ["Details"] = "contacto y sucursales",
        ["Workshop"] = "taller", ["GeneralReviewFee"] = "taller", ["DeviceFees"] = "taller", ["ServiceTerms"] = "condiciones del servicio",
        ["DefaultDeliveryDays"] = "taller", ["WarrantyDays"] = "garantía", ["RepairWithoutApproval"] = "taller", ["Reminder"] = "recordatorios",
        ["BoardAmberDays"] = "tablero", ["BoardRedDays"] = "tablero", ["BoardNotifyByEmail"] = "avisos", ["OrderTemplates"] = "plantillas de mensajes",
        ["FieldVisitChecklists"] = "visitas", ["OnSiteOpening"] = "visitas", ["OnSiteClosing"] = "visitas", ["OnSiteTypesJson"] = "visitas",
        ["NotifyVisitDeparture"] = "avisos", ["NotifyVisitReschedule"] = "avisos", ["NotifyVisitReport"] = "avisos", ["NotifyVisitReminder"] = "avisos",
        ["TicketLogo"] = "comprobantes", ["Activity"] = "actividad", ["WorkshopFocus"] = "actividad",
    };

    public static IReadOnlyList<AuditChange> Changes(EntityEntry entry)
    {
        var changes = new List<AuditChange>();
        foreach (var (name, label) in Fields)
        {
            var property = entry.Property(name);
            if (property.IsModified && !Equals(property.OriginalValue, property.CurrentValue))
                changes.Add(new(label, Text(property.OriginalValue), Text(property.CurrentValue)));
        }
        if (entry.Property(nameof(Company.LogoImage)) is { IsModified: true } logo &&
            !(logo.OriginalValue as byte[] ?? []).AsSpan().SequenceEqual(logo.CurrentValue as byte[] ?? []))
            changes.Add(new("Logo", null, logo.CurrentValue is null ? "Eliminado" : "Actualizado"));
        // Las preferencias pueden contener datos internos: solo se anota qué secciones cambiaron, no su contenido.
        if (entry.Property(nameof(Company.TechnicalPreferencesJson)) is { IsModified: true } settings &&
            Sections(settings.OriginalValue as string, settings.CurrentValue as string) is { Length: > 0 } sections)
            changes.Add(new("Preferencias", null, "Cambió: " + string.Join(", ", sections)));
        return changes;
    }

    public static AuditLog Entry(Company company, IReadOnlyList<AuditChange> changes,
        DateTimeOffset now, Guid? userId, string userName) =>
        AuditLog.Create(AuditScope.Platform, AuditCategory.DataChange, company.Id, now, userId, userName, "company.settings_updated",
            $"Cambió la configuración de {company.Slug}: {string.Join(", ", changes.Select(c => c.Field))}.", "Company", company.Id.ToString(),
            detail: new AuditDetail { Object = company.Name, Changes = changes });

    private static string? Text(object? value) => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);

    private static string[] Sections(string? before, string? after)
    {
        var old = Parse(before);
        var current = Parse(after);
        return [.. old.Select(p => p.Key).Union(current.Select(p => p.Key)).Where(k => !JsonNode.DeepEquals(old[k], current[k]))
            .Select(k => SectionNames.GetValueOrDefault(k, "otras opciones")).Distinct().Order()];
    }

    private static JsonObject Parse(string? json)
    {
        try { return string.IsNullOrWhiteSpace(json) ? [] : JsonNode.Parse(json) as JsonObject ?? []; }
        catch (JsonException) { return []; }
    }
}
