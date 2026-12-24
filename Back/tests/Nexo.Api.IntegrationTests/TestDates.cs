using System.Net.Http.Json;
using System.Globalization;

namespace Nexo.Api.IntegrationTests;

/// <summary>Fechas relativas al día de Ecuador: una fecha fija deja de ser válida cuando pasa.</summary>
internal static class TestDates
{
    public static DateOnly Today => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5)).DateTime);

    public static string InDays(int days) => Today.AddDays(days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Primer día con hora libre para el técnico desde hoy + <paramref name="fromDays"/>: salta feriados y agenda llena.</summary>
    public static async Task<(DateOnly Date, TimeOnly Time)> FreeVisitSlotAsync(HttpClient client, Guid technician, int fromDays, CancellationToken ct)
    {
        for (var day = fromDays; day < fromDays + 15; day++)
        {
            var slots = await client.GetFromJsonAsync<System.Text.Json.JsonElement>(
                $"/api/visitas/disponibilidad?tecnicoId={technician}&fecha={InDays(day)}&duracionMin=30", ct);
            var free = slots.GetProperty("horasLibres").EnumerateArray().Select(h => h.GetString()!).FirstOrDefault();
            if (free is not null) return (Today.AddDays(day), TimeOnly.Parse(free, CultureInfo.InvariantCulture));
        }
        throw new InvalidOperationException("No hay horas libres para agendar la visita de prueba.");
    }
}
