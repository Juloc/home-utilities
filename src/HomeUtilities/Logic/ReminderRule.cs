namespace HomeUtilities.Logic;

/// <summary>When the monthly reminder to read the meters is due (docs/PLAN-v0.1.md, 2e): the second Saturday of the month (day 8 to 14), from 11:00 until before 16:00 Europe/Berlin. A pure rule: no clock, no database.</summary>
public static class ReminderRule
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    /// <summary>The first hour of the window (Berlin time) and the hour that is already outside.</summary>
    public const int FromHour = 11, UntilHour = 16;

    /// <summary>Whether the reminder may be sent at this instant.</summary>
    public static bool Due(DateTimeOffset now)
    {
        var local = TimeZoneInfo.ConvertTime(now, Berlin);
        return local.DayOfWeek == DayOfWeek.Saturday && local.Day is >= 8 and <= 14 && local.Hour >= FromHour && local.Hour < UntilHour;
    }

    /// <summary>The month the instant belongs to in Berlin, as <c>YYYY-MM</c> (the key of the table of sent months).</summary>
    public static string Month(DateTimeOffset now) => TimeZoneInfo.ConvertTime(now, Berlin).ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
}
