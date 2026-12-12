using System.Text.RegularExpressions;

namespace HomeUtilities.Logic;

/// <summary>A meter reading as the cards store it: local time <c>t</c> (a string, as it was typed), value <c>v</c>, and <c>neu</c> for a replaced meter.</summary>
public sealed record Reading(string T, decimal V, bool Neu = false)
{
    /// <summary>The instant of <see cref="T"/>, as <c>Date.parse</c> reads it.</summary>
    public long Ms => JsTime.Parse(T);
}

/// <summary>What <see cref="Checks.Check"/> found: <c>Block</c> = cannot be right, <c>Warn</c> = please look again, both empty = fine.</summary>
public sealed record CheckResult(Reading? Before, string Block, string Warn);

/// <summary>Ports <c>parseValue</c>, <c>normSerial</c> and <c>check</c> of <c>www/calc.js</c> (<c>exifDate</c> is not ported in milestone 1).</summary>
public static partial class Checks
{
    [GeneratedRegex(@"^[0-9]+(\.[0-9]+)?$")]
    private static partial Regex Plain();

    [GeneratedRegex(@"\s")]
    private static partial Regex Spaces();

    [GeneratedRegex("[^A-Z0-9]")]
    private static partial Regex NotSerial();

    /// <summary>The number a person typed ("1 234,5" is 1234.5), or null when it is not a plain number.</summary>
    public static decimal? ParseValue(string? text)
    {
        var t = Spaces().Replace(text ?? "", "");
        var comma = t.IndexOf(',', StringComparison.Ordinal);
        if (comma >= 0) t = t[..comma] + "." + t[(comma + 1)..];
        return Plain().IsMatch(t) && decimal.TryParse(t, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    /// <summary>A serial number without spaces and signs, upper case.</summary>
    public static string NormSerial(string? s) => NotSerial().Replace((s ?? "").ToUpperInvariant().Replace("ß", "SS", StringComparison.Ordinal), "");

    /// <summary>What speaks against saving this reading (value <paramref name="v"/> at time <paramref name="t"/>). <paramref name="now"/> is the clock in ms (JavaScript reads it itself).</summary>
    public static CheckResult Check(IEnumerable<Reading> readings, decimal v, string t, bool neu, long now, Limit? limit = null)
    {
        limit ??= new Limit(1, 0.4m);
        var at = JsTime.Parse(t);
        var others = readings.OrderBy(r => r.Ms).ToList();
        var before = others.LastOrDefault(r => r.Ms <= at);
        var after = others.FirstOrDefault(r => r.Ms > at);
        string block = "", warn = "";
        if (at > now + JsTime.HourMs) block = "Das Datum liegt in der Zukunft.";
        else if (before is not null && !neu && v < before.V) block = "Kleiner als der Stand davor. Zahl prüfen, oder „Neuer Zähler“ ankreuzen.";
        else if (after is not null && !after.Neu && v > after.V) block = "Größer als eine spätere Ablesung.";
        else if (before is not null && !neu)
        {
            var days = Math.Max((at - before.Ms) / (decimal)JsTime.DayMs, 1);
            var perDay = (v - before.V) / days;
            if (v - before.V > limit.Min && perDay > limit.PerDay) warn = "Ungewöhnlich viel Verbrauch. Bitte die Zahl noch einmal ansehen.";
        }
        return new CheckResult(before, block, warn);
    }
}
