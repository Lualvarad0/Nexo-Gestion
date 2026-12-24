namespace Nexo.Domain.Platform;

/// <summary>Cómo tiene su plan la empresa. Cortesía y Prueba no cuestan nada.</summary>
public enum PlanPayment { Courtesy, Trial, Paid }

/// <summary>Qué pasa cuando termina una cortesía o una prueba.</summary>
public enum PlanEnd
{
    /// <summary>Avisa al superadministrador antes y espera su decisión: la empresa sigue igual.</summary>
    NotifyMe,
    MoveToBasic,
    /// <summary>Pasa a pagado si los cobros están activos. Si no, sigue sin costo hasta que se activen.</summary>
    MoveToPaid,
}

/// <summary>Condiciones con las que una empresa tiene su plan. No existe mientras no tenga plan.</summary>
public sealed class Subscription
{
    public const int TrialDays = 14;
    public const int CourtesyNoticeDays = 7;
    public const int TrialNoticeDays = 3;

    private Subscription() { }

    public PlanPayment Payment { get; private set; }
    /// <summary>Primer día, en Ecuador.</summary>
    public DateOnly Since { get; private set; }
    /// <summary>Último día incluido. Nulo: sin fecha.</summary>
    public DateOnly? Until { get; private set; }
    public PlanEnd? AtEnd { get; private set; }
    public string Reason { get; private set; } = "";
    public DateTimeOffset AssignedAt { get; private set; }
    /// <summary>Cuándo pasó el límite de usuarios. Se pone una sola vez por asignación.</summary>
    public DateTimeOffset? GraceStartedAt { get; private set; }

    public static Subscription Courtesy(DateOnly today, DateOnly? until, PlanEnd? atEnd, string reason, DateTimeOffset now) =>
        new() { Payment = PlanPayment.Courtesy, Since = today, Until = until, AtEnd = until is null && atEnd != PlanEnd.MoveToPaid ? null : atEnd ?? PlanEnd.NotifyMe, Reason = reason, AssignedAt = now };

    public static Subscription Trial(DateOnly today, PlanEnd atEnd, string reason, DateTimeOffset now) =>
        new() { Payment = PlanPayment.Trial, Since = today, Until = today.AddDays(TrialDays), AtEnd = atEnd, Reason = reason, AssignedAt = now };

    public static Subscription Paid(DateOnly today, string reason, DateTimeOffset now) =>
        new() { Payment = PlanPayment.Paid, Since = today, Reason = reason, AssignedAt = now };

    /// <summary>Días que faltan para el último día. Negativo si ya terminó.</summary>
    public int? DaysLeft(DateOnly today) => Until is { } until ? until.DayNumber - today.DayNumber : null;

    public bool EndsSoon(DateOnly today) => DaysLeft(today) is { } days && days <= (Payment == PlanPayment.Trial ? TrialNoticeDays : CourtesyNoticeDays);

    /// <summary>La prueba corre desde que la empresa puede entrar, no desde que se creó.</summary>
    internal Subscription StartingOn(DateOnly today) => Payment != PlanPayment.Trial || Until is not { } until ? this :
        new() { Payment = Payment, Since = today, Until = today.AddDays(until.DayNumber - Since.DayNumber), AtEnd = AtEnd, Reason = Reason, AssignedAt = AssignedAt };

    public void StartGrace(DateTimeOffset now) => GraceStartedAt ??= now;
    public void ClearGrace() => GraceStartedAt = null;
}
