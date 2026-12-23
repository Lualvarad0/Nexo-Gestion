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

    public static IReadOnlyList<(string Field, string? Before, string? After)> Changes(EntityEntry entry)
    {
        var changes = new List<(string, string?, string?)>();
        foreach (var (name, label) in Fields)
        {
            var property = entry.Property(name);
            if (property.IsModified && !Equals(property.OriginalValue, property.CurrentValue))
                changes.Add((label, Text(property.OriginalValue), Text(property.CurrentValue)));
        }
        if (entry.Property(nameof(Company.LogoImage)) is { IsModified: true } logo &&
            !(logo.OriginalValue as byte[] ?? []).AsSpan().SequenceEqual(logo.CurrentValue as byte[] ?? []))
            changes.Add(("Logo", null, logo.CurrentValue is null ? "Eliminado" : "Actualizado"));
        // Las preferencias pueden contener datos internos: solo se anota qué secciones cambiaron, no su contenido.
        if (entry.Property(nameof(Company.TechnicalPreferencesJson)) is { IsModified: true } settings &&
            Sections(settings.OriginalValue as string, settings.CurrentValue as string) is { Length: > 0 } sections)
            changes.Add(("Preferencias", null, "Cambió: " + string.Join(", ", sections)));
        return changes;
    }

    public static AuditLog Entry(Company company, IReadOnlyList<(string Field, string? Before, string? After)> changes,
        DateTimeOffset now, Guid? userId, string userName) =>
        AuditLog.Create(AuditScope.Platform, AuditCategory.DataChange, company.Id, now, userId, userName, "company.settings_updated",
            $"Cambió la configuración de {company.Slug}: {string.Join(", ", changes.Select(c => c.Field))}.", "Company", company.Id.ToString(),
            JsonSerializer.Serialize(changes.Select(c => new { field = c.Field, before = c.Before, after = c.After }), JsonSerializerOptions.Web));

    private static string? Text(object? value) => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);

    private static string[] Sections(string? before, string? after)
    {
        var old = Parse(before);
        var current = Parse(after);
        return [.. old.Select(p => p.Key).Union(current.Select(p => p.Key)).Where(k => !JsonNode.DeepEquals(old[k], current[k])).Order()];
    }

    private static JsonObject Parse(string? json)
    {
        try { return string.IsNullOrWhiteSpace(json) ? [] : JsonNode.Parse(json) as JsonObject ?? []; }
        catch (JsonException) { return []; }
    }
}
