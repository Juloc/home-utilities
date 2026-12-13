using HomeUtilities.Logic;

namespace HomeUtilities.Tests;

/// <summary>The time and number rules of the JavaScript, one by one (docs/ARCHITECTURE.md section 4, JsTime rules).</summary>
public class JsTimeTests
{
    [Fact]
    public void A_date_only_string_is_UTC_midnight()
    {
        Assert.Equal(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(), JsTime.Parse("2024-01-01"));
    }

    [Fact]
    public void A_date_with_time_but_no_offset_is_Berlin_time_not_the_machine_zone()
    {
        // winter: UTC+1, summer: UTC+2
        Assert.Equal(new DateTimeOffset(2026, 1, 15, 11, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(), JsTime.Parse("2026-01-15T12:00:00"));
        Assert.Equal(new DateTimeOffset(2026, 7, 15, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(), JsTime.Parse("2026-07-15T12:00:00"));
        Assert.Equal(JsTime.Parse("2026-07-15T12:00:00"), JsTime.Parse("2026-07-15T12:00"));
    }

    [Fact]
    public void A_string_with_Z_or_an_offset_is_that_instant()
    {
        Assert.Equal(JsTime.Parse("2026-08-01T00:00:00Z"), JsTime.Parse("2026-08-01T02:00:00+02:00"));
        Assert.Equal(JsTime.Parse("2026-08-01T00:00:00Z"), JsTime.Parse("2026-07-31T22:30:00-01:30"));
        Assert.Equal(JsTime.Parse("2026-08-01T00:00:00.500Z"), JsTime.Parse("2026-08-01T00:00:00Z") + 500);
    }

    [Theory]
    [InlineData("")]
    [InlineData("2026-13-01")]
    [InlineData("2026-02-30")]
    [InlineData("hello")]
    [InlineData("2026-1-1")]
    public void An_invalid_date_is_not_parsed(string text)
    {
        Assert.False(JsTime.TryParse(text, out _));
    }

    [Fact]
    public void The_two_DST_days_of_2025()
    {
        // 2025-03-30: 02:30 does not exist and counts as 03:30; 2025-10-26: 02:30 happens twice and counts the first time (summer time)
        Assert.Equal(JsTime.Parse("2025-03-30T03:30:00"), JsTime.Parse("2025-03-30T02:30:00"));
        Assert.Equal(new DateTimeOffset(2025, 10, 26, 0, 30, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(), JsTime.Parse("2025-10-26T02:30:00"));
        // a day at noon is 23 or 25 hours after the day before's noon around the change
        Assert.Equal(23 * JsTime.HourMs, JsTime.Local(2025, 2, 30, 12) - JsTime.Local(2025, 2, 29, 12));
        Assert.Equal(25 * JsTime.HourMs, JsTime.Local(2025, 9, 26, 12) - JsTime.Local(2025, 9, 25, 12));
    }

    [Fact]
    public void Local_parts_overflow_like_new_Date()
    {
        Assert.Equal(JsTime.Local(2027, 0, 1), JsTime.Local(2026, 12, 1));
        Assert.Equal(JsTime.Local(2026, 1, 1), JsTime.Local(2026, 0, 32));
        Assert.Equal(JsTime.Local(2026, 11, 11, 12), JsTime.Parse("2026-12-11T12:00:00"));
    }

    [Fact]
    public void Local_fields_day_start_and_hour()
    {
        var t = JsTime.Parse("2026-02-14T23:30:00");
        Assert.Equal(new JsTime.Fields(2026, 1, 14, 23, 30), JsTime.LocalFields(t));
        Assert.Equal(JsTime.Local(2026, 1, 14), JsTime.DayStart(t));
        Assert.Equal(JsTime.Parse("2026-02-14T23:00:00"), JsTime.Hour(t));
        Assert.Equal("2026-02-14", JsTime.IsoDay(t));
        Assert.Equal(2026, JsTime.LocalYear(JsTime.Parse("2026-12-31T23:59:00")));
    }

    [Fact]
    public void Iso_is_toISOString()
    {
        Assert.Equal("2026-01-15T11:00:00.000Z", JsTime.Iso(JsTime.Parse("2026-01-15T12:00:00")));
    }

    [Theory]
    [InlineData(0.12345, 0.1235)]     // half goes up, as Math.round does
    [InlineData(-0.00005, 0.0)]       // half toward +infinity: -0.5 rounds to -0, not -1
    [InlineData(-0.00015, -0.0001)]
    [InlineData(2.00004, 2.0)]
    public void Round_is_Math_round_to_four_decimals(double input, double expected)
    {
        Assert.Equal((decimal)expected, JsTime.Round((decimal)input));
    }

    [Fact]
    public void Euro_rounds_to_cents()
    {
        Assert.Equal(1.01m, JsTime.Euro(1.005m));
        Assert.Equal(-1.0m, JsTime.Euro(-1.005m));
    }
}
