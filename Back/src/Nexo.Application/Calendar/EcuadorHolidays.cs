namespace Nexo.Application.Calendar;

public sealed record NationalHoliday(DateOnly Date, string Name, DateOnly? MovedFrom);

/// <summary>
/// Feriados nacionales de Ecuador calculados por año (Código del Trabajo, art. 65, y su regla de traslados). Los que caen
/// martes pasan al lunes anterior; miércoles o jueves, al viernes de esa semana; sábado, al viernes anterior; domingo, al
/// lunes siguiente. No se trasladan el 1 de enero, el Carnaval, el Viernes Santo ni el 25 de diciembre. El Gobierno puede
/// decretar cambios para un año puntual: en ese caso la empresa registra el ajuste como evento de empresa o festivo.
/// </summary>
public static class EcuadorHolidays
{
    public static IReadOnlyList<NationalHoliday> For(int year)
    {
        var easter = Easter(year);
        var fixedDays = new List<NationalHoliday>
        {
            new(new DateOnly(year, 1, 1), "Año Nuevo", null),
            new(easter.AddDays(-48), "Carnaval", null),
            new(easter.AddDays(-47), "Carnaval", null),
            new(easter.AddDays(-2), "Viernes Santo", null),
            new(new DateOnly(year, 12, 25), "Navidad", null),
        };
        var movable = new (int Month, int Day, string Name)[]
        {
            (5, 1, "Día del Trabajo"),
            (5, 24, "Batalla de Pichincha"),
            (8, 10, "Primer Grito de Independencia"),
            (10, 9, "Independencia de Guayaquil"),
            (11, 2, "Día de los Difuntos"),
            (11, 3, "Independencia de Cuenca"),
        };
        var result = new List<NationalHoliday>(fixedDays);
        foreach (var (month, day, name) in movable)
        {
            var original = new DateOnly(year, month, day);
            var moved = Move(original);
            // Si el traslado cae sobre otro feriado (por ejemplo, 2 y 3 de noviembre en lunes y martes), se queda en su fecha.
            var target = result.Any(h => h.Date == moved) ? original : moved;
            result.Add(new NationalHoliday(target, name, target == original ? null : original));
        }
        return [.. result.OrderBy(h => h.Date)];
    }

    public static IEnumerable<NationalHoliday> Between(DateOnly from, DateOnly to) =>
        Enumerable.Range(from.Year, to.Year - from.Year + 1).SelectMany(For).Where(h => h.Date >= from && h.Date <= to);

    private static DateOnly Move(DateOnly d) => d.DayOfWeek switch
    {
        DayOfWeek.Tuesday => d.AddDays(-1),
        DayOfWeek.Wednesday => d.AddDays(2),
        DayOfWeek.Thursday => d.AddDays(1),
        DayOfWeek.Saturday => d.AddDays(-1),
        DayOfWeek.Sunday => d.AddDays(1),
        _ => d,
    };

    /// <summary>Domingo de Pascua (algoritmo de Meeus/Jones/Butcher para el calendario gregoriano).</summary>
    public static DateOnly Easter(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3;
        int h = (19 * a + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451;
        int month = (h + l - 7 * m + 114) / 31, day = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(year, month, day);
    }
}
