using Nexo.Application.Common;

namespace Nexo.Application.Tests;

public sealed class DateRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 23);

    [Theory]
    [InlineData(DateField.Birth, "1926-12-23", "2026-12-23")]
    [InlineData(DateField.Purchase, "2000-01-01", "2026-12-23")]
    [InlineData(DateField.Money, "2026-11-01", "2026-12-23")]
    [InlineData(DateField.Promise, "2026-12-23", "2027-06-23")]
    [InlineData(DateField.Visit, "2026-12-23", "2027-03-23")]
    [InlineData(DateField.Term, "2026-12-23", "2031-12-23")]
    [InlineData(DateField.Report, "2020-01-01", "2026-12-23")]
    public void Each_field_accepts_only_its_own_period(DateField field, string min, string max)
    {
        var (from, to) = (DateOnly.Parse(min), DateOnly.Parse(max));
        Assert.Equal((from, to), DateRules.Limits(field, Today));
        Assert.Null(DateRules.Check(field, from, Today));
        Assert.Null(DateRules.Check(field, to, Today));
        Assert.NotNull(DateRules.Check(field, from.AddDays(-1), Today));
        Assert.NotNull(DateRules.Check(field, to.AddDays(1), Today));
        Assert.Null(DateRules.Check(field, null, Today));
    }

    [Fact]
    public void A_stored_date_can_stay_but_a_new_one_must_be_valid()
    {
        var old = Today.AddDays(-30);
        Assert.Null(DateRules.Check(DateField.Promise, old, Today, stored: old));
        Assert.NotNull(DateRules.Check(DateField.Promise, old.AddDays(1), Today, stored: old));
    }

    [Theory]
    [InlineData("2026-12-24T04:59:59Z", "2026-12-23")]
    [InlineData("2026-12-24T05:00:00Z", "2026-12-24")]
    public void Today_is_the_day_in_Ecuador(string utc, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), DateRules.Today(new Clock(DateTimeOffset.Parse(utc))));

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
