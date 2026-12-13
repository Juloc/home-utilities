using System.Text.Json.Nodes;

namespace HomeUtilities.Logic;

public sealed record BillLine(string Name, decimal? N, string? Unit, string? T, bool Guess, decimal Eur);

public sealed record ForecastResult(int RateYear, string Since, IReadOnlyList<BillLine> Lines, decimal Total, decimal Paid, decimal Result, bool Missing, bool Early);

public sealed record PreviewOwn(decimal Energy, decimal House, decimal Reserve, decimal Total, decimal Result, int RateYear);

public sealed record NamedAmount(string Name, decimal Eur);

public sealed record PreviewResult(decimal? Fee, decimal Paid, decimal? Plan, IReadOnlyList<NamedAmount> Lines, PreviewOwn? Own);

public sealed record SolarYear(int Year, decimal Kwh, decimal Eur);

/// <summary><c>First</c> and <c>Done</c> are instants (ms); <c>Done</c> is null without a forecast.</summary>
public sealed record PaybackResult(decimal Cost, decimal Saved, decimal Left, long? First, IReadOnlyList<SolarYear> Years, decimal? PerYear, long? Done, IReadOnlyList<NamedAmount> Items, bool Mixed);

public sealed record PaymentItem(int Year, string? Due, int? Expected, decimal? Amount, bool Estimate);

public sealed record FeeInfo(int Year, decimal? Now, decimal? Next);

public sealed record PaymentsResult(IReadOnlyList<PaymentItem> Items, FeeInfo Fee);

/// <summary>Ports <c>paidFor</c>, <c>forecast</c>, <c>preview</c>, <c>powerCost</c>, <c>payback</c> and <c>payments</c> of <c>www/calc.js</c> (house statement, solar, what is still to pay).</summary>
public static class Money
{
    private static JsonNode? YearEntry(JsonNode? config, int year) => J.Get(config, "house", "years", year.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static List<(int Year, JsonNode? Entry)> YearEntries(JsonNode? config) =>
        J.Get(config, "house", "years") is JsonObject o
            ? [.. o.Where(kv => int.TryParse(kv.Key, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _))
                .Select(kv => (Year: int.Parse(kv.Key, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture), Entry: kv.Value)).OrderBy(x => x.Year)]
            : [];

    /// <summary>What was paid for a year: the entry's <c>paid</c>, else twelve monthly fees, else null.</summary>
    public static decimal? PaidFor(JsonNode? entry) => J.Num(J.Get(entry, "paid")) ?? (J.Num(J.Get(entry, "fee")) is { } fee and not 0 ? (decimal?)(fee * 12) : null);

    private sealed record Start(string Date, IReadOnlyDictionary<string, decimal> Values);

    /// <summary>Start values for the next year while the bill is not entered yet: the photos around the turn of the year.</summary>
    private static Start? EndReadings(Dictionary<string, List<Reading>> meters, int year)
    {
        long a = JsTime.Local(year, 10, 15), b = JsTime.Local(year + 1, 0, 10);
        var values = new Dictionary<string, decimal>();
        string? date = null;
        foreach (var (id, list) in meters)
        {
            var r = list.OrderBy(x => x.Ms).LastOrDefault(x => x.Ms >= a && x.Ms < b);
            if (r is null) continue;
            values[id] = r.V;
            if (date is null || string.CompareOrdinal(r.T, date) > 0) date = r.T;
        }
        return date is null ? null : new Start(date, values);
    }

    private static Start? ConfigRead(JsonNode? read)
    {
        if (read is not JsonObject o || J.Str(o["date"]) is not { } date) return null;
        return new Start(date, o.Where(kv => kv.Key != "date" && J.IsNum(kv.Value)).ToDictionary(kv => kv.Key, kv => J.Num(kv.Value)!.Value));
    }

    private static decimal N(JsonNode? node) => J.Num(node) ?? 0;

    /// <summary>Same arithmetic as the bill, with this year's readings and the newest known prices. Null when the data for it is not there.</summary>
    public static ForecastResult? Forecast(JsonNode? config, Dictionary<string, List<Reading>> meters, int year)
    {
        var rateYear = YearEntries(config).Where(x => x.Year <= year && J.Get(x.Entry, "bill") is not null).Select(x => x.Year).DefaultIfEmpty(0).Max();
        var start = ConfigRead(J.Get(YearEntry(config, year - 1), "read")) ?? EndReadings(meters, year - 1);
        var paid = PaidFor(YearEntry(config, year));
        if (rateYear == 0 || start is null || paid is null) return null;
        var bill = J.Get(YearEntry(config, rateYear), "bill");
        var latest = Year.LatestFor(year, meters);
        (decimal N, string T)? Use(string id)
        {
            if (!latest.TryGetValue(id, out var r) || r is null || !start.Values.TryGetValue(id, out var from)) return null;
            if (r.Ms <= JsTime.Parse(start.Date) + 7 * JsTime.DayMs || r.V < from) return null;
            return (JsTime.Round(r.V - from), r.T);
        }
        var heat = Use("waerme");
        var warm = Use("bad_warm");
        var bath = Use("bad_kalt");
        var cellar = Use("keller");
        var guess = cellar is null;
        var cellarN = cellar?.N ?? J.Num(J.Get(config, "house", "cellarGuess")) ?? 0;
        var cold = JsTime.Round((bath?.N ?? 0) + cellarN + (warm?.N ?? 0));
        decimal Line(JsonNode? price, JsonNode? fixedFee, decimal n) => JsTime.Euro(n * N(price) + N(fixedFee));
        var lines = new List<BillLine>
        {
            new("Heizung", heat?.N ?? 0, "kWh", heat?.T, false, Line(J.Get(bill, "price", "heat"), J.Get(bill, "fixed", "heat"), heat?.N ?? 0)),
            new("Warmwasser erwärmen", warm?.N ?? 0, "m³", warm?.T, false, Line(J.Get(bill, "price", "warm"), J.Get(bill, "fixed", "warm"), warm?.N ?? 0)),
            new("Wasser und Abwasser", cold, "m³", bath?.T, guess, Line(J.Get(bill, "price", "water"), J.Get(bill, "fixed", "water"), cold)),
            new("Haus (Versicherung, Hausmeister, Verwaltung …)", null, null, null, false, N(J.Get(bill, "house"))),
            new("Rücklage", null, null, null, false, N(J.Get(bill, "reserve"))),
        };
        var sum = JsTime.Euro(lines.Sum(l => l.Eur));
        var early = heat is null || JsTime.Parse(heat.Value.T) < JsTime.Local(year, 9, 1);
        return new ForecastResult(rateYear, start.Date, lines, sum, paid.Value, JsTime.Euro(sum - paid.Value), heat is null || warm is null || bath is null, early);
    }

    /// <summary>A year that has not started: what the budget plans, and what it would cost with the use of the year before (newest known prices; house costs and reserve from the new budget). Null without a budget.</summary>
    public static PreviewResult? Preview(JsonNode? config, Dictionary<string, List<Reading>> meters, int year)
    {
        var entry = YearEntry(config, year);
        var paid = PaidFor(entry);
        if (paid is null) return null;
        var basis = Forecast(config, meters, year - 1);
        PreviewOwn? own = null;
        if (basis is { Early: false, Missing: false })
        {
            var bill = J.Get(YearEntry(config, basis.RateYear), "bill");
            var energy = JsTime.Euro(basis.Lines.Take(3).Sum(l => l.Eur));
            var house = J.Num(J.Get(entry, "house")) ?? N(J.Get(bill, "house"));
            var reserve = J.Num(J.Get(entry, "reserve")) ?? N(J.Get(bill, "reserve"));
            var sum = JsTime.Euro(energy + house + reserve);
            own = new PreviewOwn(energy, house, reserve, sum, JsTime.Euro(sum - paid.Value), basis.RateYear);
        }
        var lines = J.Items(J.Get(entry, "lines")).Select(l => new NamedAmount(J.Str(J.At(l, 0)) ?? "", N(J.At(l, 1)))).ToList();
        return new PreviewResult(J.Num(J.Get(entry, "fee")), paid.Value, J.Num(J.Get(entry, "plan")), lines, own);
    }

    /// <summary>Electricity for a whole year at the newest price and base fee.</summary>
    public static decimal PowerCost(Meter meter, decimal kwh)
    {
        static decimal Last(IReadOnlyList<PriceEntry> list) => list.Count > 0 ? list[^1].Value : 0;
        return JsTime.Euro(kwh * Last(meter.Prices) + 365 * Last(meter.Fixed));
    }

    /// <summary>How much of the solar system has paid for itself: every solar kWh counts with the electricity price of its day. <paramref name="rows"/>: all solar days ever. <paramref name="now"/> in ms.</summary>
    public static PaybackResult? Payback(RowSet rows, JsonNode? config, Meter power, long now)
    {
        var items = J.Items(J.Get(config, "solar", "items")).Select(i => new NamedAmount(J.Str(J.At(i, 0)) ?? "", N(J.At(i, 1)))).ToList();
        var id = J.Id(J.Get(config, "power", "solar"));
        if (items.Count == 0 || id is null) return null;
        // "since" is a date in local time: local midnight. Text that is no date is NaN in JavaScript: no row is before it (every row counts, and it is not "mixed").
        long since = J.Id(J.Get(config, "solar", "since")) is { } s ? (JsTime.TryParse(s + "T00:00:00", out var sinceMs) ? sinceMs : long.MinValue) : 0;
        decimal Price(long ms) => (power.Prices.LastOrDefault(e => JsTime.Parse(e.From) <= ms) ?? power.Prices[0]).Value;
        var years = new SortedDictionary<int, (decimal Kwh, decimal Eur)>();
        long? first = null, measuredFrom = null;
        decimal saved = 0, last12 = 0;
        foreach (var r in rows.Of(id))
        {
            if (r.Start > now) continue;
            // The yearly yield for the forecast uses every measurement, also from a system that is not counted as savings.
            if (measuredFrom is null || r.Start < measuredFrom) measuredFrom = r.Start;
            if (r.Start >= now - 365 * JsTime.DayMs) last12 += r.Change;
            if (r.Start < since) continue;
            var money = r.Change * Price(r.Start);
            var year = JsTime.LocalYear(r.Start);
            years.TryGetValue(year, out var have);
            var (kwh, eur) = have;
            years[year] = (kwh + r.Change, eur + money);
            saved += money;
            if (first is null || r.Start < first) first = r.Start;
        }
        var cost = JsTime.Euro(items.Sum(i => i.Eur));
        var left = JsTime.Euro(cost - saved);
        // A forecast needs a whole year: a summer alone would promise too much, a winter too little.
        decimal? perYear = measuredFrom is not null && measuredFrom <= now - 360 * JsTime.DayMs ? JsTime.Euro(last12 * Price(now)) : null;
        // In decimal, so a tiny yield cannot overflow; a day after year 9999 cannot be shown, so there is none.
        long? done = null;
        if (left > 0 && perYear > 0 && now + left / perYear.Value * 365 * JsTime.DayMs is var at && at <= DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()) done = (long)at;
        return new PaybackResult(cost, JsTime.Euro(saved), left, first, [.. years.Select(y => new SolarYear(y.Key, y.Value.Kwh, y.Value.Eur))], perYear, done, items, since > now - 365 * JsTime.DayMs);
    }

    /// <summary>What is still to pay: settled bills until their due date, estimates for years without a bill, and the monthly fee. <paramref name="today"/> in ms.</summary>
    public static PaymentsResult Payments(JsonNode? config, Dictionary<string, List<Reading>> meters, long today)
    {
        var items = new List<PaymentItem>();
        var thisYear = JsTime.LocalYear(today);
        foreach (var (year, entry) in YearEntries(config))
        {
            if (J.Has(entry, "result"))
            {
                if (J.Str(J.Get(entry, "due")) is { Length: > 0 } due && string.CompareOrdinal(due, JsTime.IsoDay(today)) >= 0) items.Add(new PaymentItem(year, due, null, J.Num(J.Get(entry, "result")), false));
            }
            else if (year <= thisYear)
            {
                if (Forecast(config, meters, year) is { Early: false } f) items.Add(new PaymentItem(year, null, year + 1, f.Result, true));
            }
        }
        var sorted = items.OrderBy(i => i.Due ?? i.Expected + "-12-31", StringComparer.Ordinal).ToList();
        return new PaymentsResult(sorted, new FeeInfo(thisYear, J.Num(J.Get(YearEntry(config, thisYear), "fee")), J.Num(J.Get(YearEntry(config, thisYear + 1), "fee"))));
    }
}
