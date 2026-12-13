using HomeUtilities.Logic;

namespace HomeUtilities.Tests;

/// <summary>The rule of the monthly reminder: second Saturday, 11:00 to 15:59 Berlin.</summary>
public class ReminderRuleTests
{
    // 2026-12: Saturdays are 5, 12, 19; winter time (UTC+1). 2026-09: Saturdays 5, 12, 19; summer time (UTC+2).
    private static DateTimeOffset Berlin(int y, int m, int d, int h, int min) =>
        TimeZoneInfo.ConvertTimeToUtc(new DateTime(y, m, d, h, min, 0), TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")) is var utc ? new DateTimeOffset(utc, TimeSpan.Zero) : default;

    [Theory]
    [InlineData(2026, 12, 12, 11, 0)]
    [InlineData(2026, 12, 12, 13, 30)]
    [InlineData(2026, 12, 12, 15, 59)]
    [InlineData(2026, 9, 12, 11, 0)]
    [InlineData(2026, 9, 12, 15, 59)]
    public void Due_on_the_second_Saturday_from_11_until_16(int y, int m, int d, int h, int min) => Assert.True(ReminderRule.Due(Berlin(y, m, d, h, min)));

    [Theory]
    [InlineData(2026, 12, 5, 12, 0)]   // first Saturday
    [InlineData(2026, 12, 19, 12, 0)]  // third Saturday
    [InlineData(2026, 12, 12, 10, 59)]
    [InlineData(2026, 12, 12, 16, 0)]
    [InlineData(2026, 9, 12, 10, 59)]
    [InlineData(2026, 9, 12, 16, 0)]
    [InlineData(2026, 12, 13, 12, 0)]  // the Sunday after
    [InlineData(2026, 12, 11, 12, 0)]  // the Friday before
    public void Not_due_outside_the_window(int y, int m, int d, int h, int min) => Assert.False(ReminderRule.Due(Berlin(y, m, d, h, min)));

    [Fact]
    public void The_window_is_Berlin_time_not_UTC_in_both_seasons()
    {
        // the edges of the window as instants
        Assert.False(ReminderRule.Due(new DateTimeOffset(2026, 9, 12, 8, 59, 0, TimeSpan.Zero)));   // 10:59 Berlin (UTC+2)
        Assert.True(ReminderRule.Due(new DateTimeOffset(2026, 9, 12, 9, 0, 0, TimeSpan.Zero)));     // 11:00 Berlin
        Assert.False(ReminderRule.Due(new DateTimeOffset(2026, 12, 12, 9, 59, 0, TimeSpan.Zero)));  // 10:59 Berlin (UTC+1)
        Assert.True(ReminderRule.Due(new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero)));   // 11:00 Berlin
        Assert.False(ReminderRule.Due(new DateTimeOffset(2026, 12, 12, 15, 0, 0, TimeSpan.Zero)));  // 16:00 Berlin
    }

    [Fact]
    public void Across_a_DST_month_the_second_Saturday_still_counts()
    {
        // 2026-10: summer time ends on Sunday 25 October; the second Saturday is 10 October (summer time), in March the change is on the 29th
        Assert.True(ReminderRule.Due(Berlin(2026, 10, 10, 12, 0)));
        Assert.True(ReminderRule.Due(Berlin(2026, 3, 14, 12, 0)));
        Assert.False(ReminderRule.Due(Berlin(2026, 10, 24, 12, 0)));
        Assert.False(ReminderRule.Due(Berlin(2026, 3, 28, 12, 0)));
    }

    [Fact]
    public void The_month_is_the_Berlin_month()
    {
        Assert.Equal("2026-12", ReminderRule.Month(new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero)));
        Assert.Equal("2027-01", ReminderRule.Month(new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero)));
    }
}
