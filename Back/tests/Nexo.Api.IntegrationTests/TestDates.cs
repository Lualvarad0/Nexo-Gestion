using System.Globalization;

namespace Nexo.Api.IntegrationTests;

/// <summary>Fechas relativas al día de Ecuador: una fecha fija deja de ser válida cuando pasa.</summary>
internal static class TestDates
{
    public static DateOnly Today => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5)).DateTime);

    public static string InDays(int days) => Today.AddDays(days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
