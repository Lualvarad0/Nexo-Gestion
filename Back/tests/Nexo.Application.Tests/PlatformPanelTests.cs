using Nexo.Application.Platform;
using Nexo.Domain.Platform;

namespace Nexo.Application.Tests;

public sealed class PlatformPanelTests
{
    private static DateTimeOffset Day(int month, int day) => new(2026, month, day, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Timeline_undoes_plan_and_status_changes()
    {
        var timeline = new CompanyTimeline(CompanyStatus.Active, PlanKeys.Enterprise, Day(1, 1), Day(1, 10), [
            new(Day(3, 1), "company.plan_changed", "Cambió el plan de Básico a Profesional.", null),
            new(Day(5, 1), "company.plan_changed", "x", """[{"field":"Plan","before":"Profesional","after":"Empresarial"}]"""),
            new(Day(6, 1), "company.suspended", "x", null),
            new(Day(7, 1), "company.reactivated", "x", """["Status"]"""),
        ], CompanyTimeline.KeysByName([]));
        Assert.Null(timeline.At(new DateTimeOffset(2025, 12, 31, 0, 0, 0, TimeSpan.Zero)));
        Assert.Equal((CompanyStatus.Pending, PlanKeys.Basic), timeline.At(Day(1, 5)));
        Assert.Equal((CompanyStatus.Active, PlanKeys.Basic), timeline.At(Day(2, 1)));
        Assert.Equal((CompanyStatus.Active, PlanKeys.Professional), timeline.At(Day(4, 1)));
        Assert.Equal((CompanyStatus.Suspended, PlanKeys.Enterprise), timeline.At(Day(6, 15)));
        Assert.Equal((CompanyStatus.Active, PlanKeys.Enterprise), timeline.At(Day(8, 1)));
    }

    [Fact]
    public void Timeline_restores_the_state_before_archiving()
    {
        var timeline = new CompanyTimeline(CompanyStatus.Archived, PlanKeys.Basic, Day(1, 1), null,
            [new(Day(4, 1), "company.archived", "x", """[{"field":"Estado","before":"Activa","after":"Archivada"}]""")], CompanyTimeline.KeysByName([]));
        Assert.True(timeline.ActiveAt(Day(3, 1)));
        Assert.False(timeline.ActiveAt(Day(5, 1)));
    }

    [Theory]
    [InlineData("hoy", "2026-12-23", 1)]
    [InlineData(null, "2026-12-17", 7)]
    [InlineData("30d", "2026-11-24", 30)]
    [InlineData("12m", "2026-01-01", 357)]
    public void Range_starts_on_the_expected_day(string? key, string from, int days)
    {
        var range = PanelRange.Parse(key, null, null, new DateOnly(2026, 12, 23)).Value;
        Assert.Equal((DateOnly.Parse(from), days), (range.From, range.Days));
        var windows = GetPlatformPanelHandler.Windows(range, Day(12, 23));
        Assert.Equal(10, windows.Count);
        Assert.Equal(Day(12, 23), windows[^1].To);
        Assert.All(windows.Zip(windows.Skip(1)), pair => Assert.Equal(pair.First.To, pair.Second.From));
    }

    [Fact]
    public void Custom_range_rejects_future_inverted_and_too_old_dates()
    {
        var today = new DateOnly(2026, 12, 23);
        Assert.True(PanelRange.Parse("personalizado", new(2026, 12, 1), today, today).IsSuccess);
        Assert.True(PanelRange.Parse("personalizado", new(2026, 12, 1), today.AddDays(1), today).IsFailure);
        Assert.True(PanelRange.Parse("personalizado", today, new(2026, 12, 1), today).IsFailure);
        Assert.True(PanelRange.Parse("personalizado", new(2019, 12, 31), today, today).IsFailure);
        Assert.True(PanelRange.Parse("90d", null, null, today).IsFailure);
    }
}
