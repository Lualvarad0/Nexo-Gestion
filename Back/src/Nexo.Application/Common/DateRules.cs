using System.Globalization;
using Nexo.Domain.Common;

namespace Nexo.Application.Common;

/// <summary>Tipo de fecha según el campo. Los mismos límites están en el selector de la web (`shared/date/date-rules.ts`).</summary>
public enum DateField
{
    /// <summary>Nacimiento: hace 100 años → hoy.</summary>
    Birth,
    /// <summary>Compra del equipo o factura de compra: 2000 → hoy.</summary>
    Purchase,
    /// <summary>Gastos, pagos y caja: inicio del mes anterior → hoy.</summary>
    Money,
    /// <summary>Entregas, retiros, devoluciones y compras por llegar: hoy → 6 meses.</summary>
    Promise,
    /// <summary>Visitas, recordatorios y tomas programadas: hoy → 3 meses.</summary>
    Visit,
    /// <summary>Reuniones, eventos y festivos de la empresa: hoy → 1 año.</summary>
    Agenda,
    /// <summary>Garantía, validez del presupuesto y próximo mantenimiento: hoy → 5 años.</summary>
    Term,
    /// <summary>Filtros y reportes: 2020 → hoy.</summary>
    Report,
    /// <summary>Fecha libre de un campo propio de la empresa: 2000 → 5 años.</summary>
    Free,
}

/// <summary>Límites de cada fecha, siempre con el día de Ecuador.</summary>
public static class DateRules
{
    private static readonly TimeZoneInfo Ecuador = TimeZoneInfo.FindSystemTimeZoneById("America/Guayaquil");

    public static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Ecuador).DateTime);

    public static (DateOnly Min, DateOnly Max) Limits(DateField field, DateOnly today) => field switch
    {
        DateField.Birth => (today.AddYears(-100), today),
        DateField.Purchase => (new DateOnly(2000, 1, 1), today),
        DateField.Money => (new DateOnly(today.Year, today.Month, 1).AddMonths(-1), today),
        DateField.Promise => (today, today.AddMonths(6)),
        DateField.Visit => (today, today.AddMonths(3)),
        DateField.Agenda => (today, today.AddYears(1)),
        DateField.Term => (today, today.AddYears(5)),
        DateField.Report => (new DateOnly(2020, 1, 1), today),
        DateField.Free => (new DateOnly(2000, 1, 1), today.AddYears(5)),
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };

    /// <summary>
    /// Error si la fecha queda fuera de los límites del campo. Sin fecha no hay error. Una fecha que ya estaba guardada
    /// (<paramref name="stored"/>) se acepta: corregir otro dato no obliga a cambiarla.
    /// </summary>
    public static Error? Check(DateField field, DateOnly? value, DateOnly today, DateOnly? stored = null)
    {
        if (value is not { } date || date == stored) return null;
        var (min, max) = Limits(field, today);
        if (date >= min && date <= max) return null;
        return Error.Validation("date.limit", date > max
            ? max == today ? "No puede ser una fecha futura." : $"La fecha máxima es {Text(max)}."
            : min == today ? "No puede ser una fecha pasada." : $"La fecha mínima es {Text(min)}.");
    }

    public static Error? Check(DateField field, DateOnly? value, TimeProvider clock, DateOnly? stored = null) =>
        Check(field, value, Today(clock), stored);

    private static string Text(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
