using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace HomeUtilities.Logic;

/// <summary>
/// The time and number rules of the JavaScript of the cards (<c>www/calc.js</c>), in one place. Instants are milliseconds since 1970 (<c>long</c>), as <c>Date.parse</c> gives them.
/// A date-only string is UTC midnight; a date and time without an offset is local time in Europe/Berlin (never the machine's zone: containers run in UTC); a string with <c>Z</c> or an offset is that instant.
/// </summary>
public static partial class JsTime
{
    public const long HourMs = 3_600_000;
    public const long DayMs = 86_400_000;

    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    [GeneratedRegex(@"^([0-9]{4})-([0-9]{2})-([0-9]{2})(?:[T ]([0-9]{2}):([0-9]{2})(?::([0-9]{2})(?:[.,]([0-9]{1,9}))?)?)?(Z|[+-][0-9]{2}:?[0-9]{2})?\z")]
    private static partial Regex Iso8601();

    /// <summary><c>Date.parse</c>: false where JavaScript gives NaN.</summary>
    public static bool TryParse(string? text, out long ms)
    {
        ms = 0;
        if (text is null) return false;
        var m = Iso8601().Match(text.Trim());
        if (!m.Success) return false;
        int year = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), month = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), day = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        if (year < 1 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return false;
        var timeGiven = m.Groups[4].Success;
        int hour = timeGiven ? int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture) : 0, minute = timeGiven ? int.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture) : 0;
        int second = m.Groups[6].Success ? int.Parse(m.Groups[6].Value, CultureInfo.InvariantCulture) : 0;
        if (hour > 23 || minute > 59 || second > 59) return false;
        var milli = m.Groups[7].Success ? int.Parse((m.Groups[7].Value + "00")[..3], CultureInfo.InvariantCulture) : 0;
        var wall = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified).AddMilliseconds(milli);
        var wallMs = new DateTimeOffset(DateTime.SpecifyKind(wall, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
        if (m.Groups[8].Success)
        {
            var zone = m.Groups[8].Value;
            if (zone == "Z") { ms = wallMs; return true; }
            var digits = zone[1..].Replace(":", "", StringComparison.Ordinal);
            var offset = (int.Parse(digits[..2], CultureInfo.InvariantCulture) * 60 + int.Parse(digits[2..], CultureInfo.InvariantCulture)) * 60_000L;
            ms = wallMs - (zone[0] == '-' ? -offset : offset);
            return true;
        }
        ms = timeGiven ? FromWall(wall) : wallMs;   // date only: UTC; date and time without an offset: local
        return true;
    }

    /// <summary><c>Date.parse</c> for a value that must be a date; an invalid one is a bug of the caller.</summary>
    public static long Parse(string text) => TryParse(text, out var ms) ? ms : throw new FormatException($"Not a date: '{text}'");

    /// <summary>The local wall time (as JavaScript's <c>new Date(y, m, d, h, …)</c> reads it) to an instant. A time that does not exist (clocks go forward) counts with the offset before the change; one that happens twice counts the first time.</summary>
    private static long FromWall(DateTime wall)
    {
        TimeSpan offset;
        if (Berlin.IsInvalidTime(wall)) offset = Berlin.BaseUtcOffset;
        else if (Berlin.IsAmbiguousTime(wall)) offset = Berlin.GetAmbiguousTimeOffsets(wall).Max();
        else offset = Berlin.GetUtcOffset(wall);
        return new DateTimeOffset(DateTime.SpecifyKind(wall, DateTimeKind.Utc)).ToUnixTimeMilliseconds() - (long)offset.TotalMilliseconds;
    }

    /// <summary><c>new Date(year, month, day, hour, minute, second)</c> in local time; <paramref name="month0"/> counts from 0 and every part may overflow, as in JavaScript.</summary>
    public static long Local(int year, int month0, int day, int hour = 0, int minute = 0, int second = 0)
    {
        var wall = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Unspecified).AddMonths(month0).AddDays(day - 1).AddHours(hour).AddMinutes(minute).AddSeconds(second);
        return FromWall(wall);
    }

    /// <summary>The local calendar fields of an instant (<c>getFullYear</c>, <c>getMonth</c> from 0, <c>getDate</c>, <c>getHours</c>).</summary>
    public readonly record struct Fields(int Year, int Month0, int Day, int Hour, int Minute);

    public static Fields LocalFields(long ms)
    {
        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(ms), Berlin);
        return new Fields(local.Year, local.Month - 1, local.Day, local.Hour, local.Minute);
    }

    public static int LocalYear(long ms) => LocalFields(ms).Year;

    /// <summary>Local midnight of the day the instant lies in.</summary>
    public static long DayStart(long ms)
    {
        var f = LocalFields(ms);
        return Local(f.Year, f.Month0, f.Day);
    }

    /// <summary>The start of the hour (<c>setMinutes(0, 0, 0)</c>). Berlin's offset is whole hours, so this is the hour in local time too.</summary>
    public static long Hour(long ms) => ms - (((ms % HourMs) + HourMs) % HourMs);

    /// <summary><c>toISOString()</c>.</summary>
    public static string Iso(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    /// <summary>The local day as <c>YYYY-MM-DD</c> (the <c>isoDay</c> of the cards).</summary>
    public static string IsoDay(long ms)
    {
        var f = LocalFields(ms);
        return $"{f.Year:0000}-{f.Month0 + 1:00}-{f.Day:00}";
    }

    /// <summary><c>Math.round</c>-style rounding to four decimals (half toward +infinity): the <c>round</c> of <c>calc.js</c>.</summary>
    public static decimal Round(decimal n) => Math.Floor(n * 10000m + 0.5m) / 10000m;

    /// <summary>The <c>euro</c> of <c>calc.js</c>: two decimals, half toward +infinity.</summary>
    public static decimal Euro(decimal n) => Math.Floor(n * 100m + 0.5m) / 100m;
}

/// <summary>Reading a JSON config the way the JavaScript does: a missing or null value is simply absent, a wrong type is "not that".</summary>
internal static class J
{
    public static JsonNode? Get(JsonNode? node, params string[] path)
    {
        foreach (var key in path)
        {
            if (node is JsonObject o && o.TryGetPropertyValue(key, out var next)) node = next;
            else return null;
        }
        return node;
    }

    /// <summary>The key is there, whatever its value, also JSON <c>null</c> (JavaScript: <c>!== undefined</c>).</summary>
    public static bool Has(JsonNode? node, string key) => node is JsonObject o && o.ContainsKey(key);

    public static string? Str(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    public static decimal? Num(JsonNode? node) => node is JsonValue v && v.TryGetValue<decimal>(out var d) ? d : null;

    public static bool IsNum(JsonNode? node) => Num(node) is not null;

    /// <summary>The element <paramref name="index"/> of an array node; null for anything else.</summary>
    public static JsonNode? At(JsonNode? node, int index) => node is JsonArray a && index < a.Count ? a[index] : null;

    public static JsonArray? Arr(JsonNode? node) => node as JsonArray;

    /// <summary>A non-empty string (JavaScript truthy for the ids and dates of the config).</summary>
    public static string? Id(JsonNode? node) => Str(node) is { Length: > 0 } s ? s : null;

    public static IEnumerable<JsonNode?> Items(JsonNode? node) => node is JsonArray a ? a : [];
}
