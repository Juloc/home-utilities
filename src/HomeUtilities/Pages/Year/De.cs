using System.Globalization;
using HomeUtilities.Logic;

namespace HomeUtilities.Yearly;

/// <summary>
/// The numbers and dates of the pages as the cards write them (<c>toLocaleString("de-DE")</c>): a comma for decimals, a point between thousands, days as 05.12.2026, in the time zone of the home (Europe/Berlin, never the machine's).
/// Written by hand because the app runs without globalization data.
/// </summary>
public static class De
{
    private static readonly NumberFormatInfo Format = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = ".", NumberGroupSizes = [3], NegativeSign = "-" };

    public static string Num(decimal n, int decimals = 0) => Math.Round(n, decimals, MidpointRounding.AwayFromZero).ToString("N" + decimals, Format);

    public static string Eur(decimal n, int decimals = 0) => Num(n, decimals) + " €";

    /// <summary>Money to the next ten, as an estimate is written ("ca. 750 €").</summary>
    public static decimal Round10(decimal n) => Math.Floor(Math.Abs(n) / 10 + 0.5m) * 10;

    /// <summary>Water in litres ("34.700 Liter" says more than "34,7 m³"), to 100 litres; energy in kWh.</summary>
    public static string Amount(decimal n, string unit) => unit == "m³" ? Num(Math.Floor(n * 10 + 0.5m) * 100) + " Liter" : Num(n) + " kWh";

    /// <summary>A reading as the card writes it: three decimals for water.</summary>
    public static string Reading(decimal v, string unit) => Num(v, unit == "m³" ? 3 : 0) + " " + unit;

    /// <summary>The day of a time (<c>2026-12-05T18:00:00</c> or a date <c>2026-12-28</c>) as 05.12.2026.</summary>
    public static string Day(string t) => Day(JsTime.Parse(t));

    public static string Day(long ms)
    {
        var f = JsTime.LocalFields(ms);
        return $"{f.Day:00}.{f.Month0 + 1:00}.{f.Year}";
    }

    /// <summary>The day without the year: 5.12.</summary>
    public static string Short(long ms)
    {
        var f = JsTime.LocalFields(ms);
        return $"{f.Day}.{f.Month0 + 1}.";
    }

    public static string Short(string t) => Short(JsTime.Parse(t));

    /// <summary>The change in per cent, rounded as JavaScript's <c>Math.round</c> (half toward plus).</summary>
    public static int Percent(decimal now, decimal before) => (int)Math.Floor((now - before) / before * 100 + 0.5m);
}
