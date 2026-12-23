using System.Text.Json;
using System.Text.RegularExpressions;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;

namespace Nexo.Application.Platform;

public sealed record CompanyEvent(DateTimeOffset At, string Action, string Description, string? Changes);

/// <summary>
/// Estado y plan que tenía una empresa en un momento pasado. Parte de lo que es hoy y deshace, del más nuevo al más antiguo,
/// los cambios que quedaron en la auditoría.
/// </summary>
public sealed partial class CompanyTimeline(CompanyStatus status, CompanyPlan plan, DateTimeOffset createdAt, DateTimeOffset? ownerJoinedAt,
    IEnumerable<CompanyEvent> events)
{
    /// <summary>Acciones de la auditoría que cambian el estado o el plan.</summary>
    public static readonly string[] Actions =
        ["company.plan_changed", "company.suspended", "company.reactivated", "company.activated", "company.archived", "company.archive_restored"];

    private readonly List<CompanyEvent> _events = [.. events.OrderByDescending(e => e.At)];

    /// <summary>Nulo si la empresa todavía no existía.</summary>
    public (CompanyStatus Status, CompanyPlan Plan)? At(DateTimeOffset moment)
    {
        if (moment < createdAt) return null;
        var (state, level) = (status, plan);
        foreach (var e in _events.TakeWhile(e => e.At > moment))
        {
            switch (e.Action)
            {
                case "company.plan_changed": level = PlanFrom(Before(e, "Plan") ?? PlanChange().Match(e.Description).Groups[1].Value) ?? level; break;
                case "company.suspended": state = CompanyStatus.Active; break;
                case "company.reactivated": state = CompanyStatus.Suspended; break;
                case "company.activated": state = CompanyStatus.Pending; break;
                case "company.archived": state = StatusFrom(Before(e, "Estado")); break;
                case "company.archive_restored": state = CompanyStatus.Archived; break;
            }
        }
        // Aceptar la invitación del propietario activa la empresa sin dejar un registro de activación aparte.
        if (state == CompanyStatus.Active && ownerJoinedAt > moment && !_events.Any(e => e.Action == "company.activated" && e.At <= moment))
            state = CompanyStatus.Pending;
        return (state, level);
    }

    public bool ActiveAt(DateTimeOffset moment) => At(moment)?.Status == CompanyStatus.Active;

    private static string? Before(CompanyEvent e, string field)
    {
        if (e.Changes is null) return null;
        try { return JsonSerializer.Deserialize<List<AuditChange>>(e.Changes, JsonSerializerOptions.Web)?.FirstOrDefault(c => c.Field == field)?.Before; }
        catch (JsonException) { return null; } // Formato antiguo: solo nombres internos de campos.
    }

    private static CompanyPlan? PlanFrom(string label) =>
        Enum.GetValues<CompanyPlan>().Where(p => PlatformShared.Plan(p) == label).Select(p => (CompanyPlan?)p).FirstOrDefault();

    private static CompanyStatus StatusFrom(string? label) =>
        Enum.GetValues<CompanyStatus>().Where(s => CompanyLabels.Status(s) == label).DefaultIfEmpty(CompanyStatus.Suspended).First();

    [GeneratedRegex("^Cambió el plan de (.+) a ")]
    private static partial Regex PlanChange();
}
