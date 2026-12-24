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
public sealed partial class CompanyTimeline(CompanyStatus status, string? plan, DateTimeOffset createdAt, DateTimeOffset? ownerJoinedAt,
    IEnumerable<CompanyEvent> events, IReadOnlyDictionary<string, string> planKeys, PlanPayment? payment = PlanPayment.Paid)
{
    /// <summary>Acciones de la auditoría que cambian el estado o el plan.</summary>
    public static readonly string[] Actions =
        ["company.plan_changed", "company.suspended", "company.reactivated", "company.activated", "company.archived", "company.archive_restored"];

    private readonly List<CompanyEvent> _events = [.. events.OrderByDescending(e => e.At)];

    /// <summary>Nulo si la empresa todavía no existía.</summary>
    public (CompanyStatus Status, string? Plan)? At(DateTimeOffset moment)
    {
        if (moment < createdAt) return null;
        var (state, level) = (status, plan);
        foreach (var e in _events.TakeWhile(e => e.At > moment))
        {
            switch (e.Action)
            {
                case "company.plan_changed": level = PlanBefore(e, level); break;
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

    /// <summary>Si en ese momento tenía el plan pagado. Las cortesías y las pruebas no dejan ingreso.</summary>
    public bool PaidAt(DateTimeOffset moment)
    {
        var terms = payment is { } current ? PlanLabels.Payment(current) : null;
        foreach (var e in _events.TakeWhile(e => e.At > moment).Where(e => e.Action == "company.plan_changed"))
            if (Change(e, "Forma de pago") is { } change) terms = change.Before;
        return terms == PlanLabels.Payment(PlanPayment.Paid);
    }

    public bool ActiveAt(DateTimeOffset moment) => At(moment)?.Status == CompanyStatus.Active;

    /// <summary>Un cambio que solo tocó las condiciones no trae el campo «Plan»: el plan era el mismo.</summary>
    private string? PlanBefore(CompanyEvent e, string? current)
    {
        if (Change(e, "Plan") is { } change) return planKeys.GetValueOrDefault(change.Before ?? "");
        var old = PlanChange().Match(e.Description);
        return old.Success ? planKeys.GetValueOrDefault(old.Groups[1].Value) : current;
    }

    private static string? Before(CompanyEvent e, string field) => Change(e, field)?.Before;

    private static AuditChange? Change(CompanyEvent e, string field)
    {
        if (e.Changes is null) return null;
        try { return JsonSerializer.Deserialize<List<AuditChange>>(e.Changes, JsonSerializerOptions.Web)?.FirstOrDefault(c => c.Field == field); }
        catch (JsonException) { return null; } // Formato antiguo: solo nombres internos de campos.
    }

    /// <summary>Clave de cada plan por su nombre actual y por el de fábrica: la auditoría guarda el nombre que se leía ese día.</summary>
    public static IReadOnlyDictionary<string, string> KeysByName(IEnumerable<Plan> plans)
    {
        var keys = Plan.Defaults.ToDictionary(p => p.Content.Name, p => p.Key);
        foreach (var known in plans) keys[known.Name] = known.Key;
        return keys;
    }

    private static CompanyStatus StatusFrom(string? label) =>
        Enum.GetValues<CompanyStatus>().Where(s => CompanyLabels.Status(s) == label).DefaultIfEmpty(CompanyStatus.Suspended).First();

    [GeneratedRegex("^Cambió el plan de (.+) a ")]
    private static partial Regex PlanChange();
}
