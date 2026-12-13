using System.Text.Json.Nodes;
using HomeUtilities.Logic;
using HomeUtilities.Service;

namespace HomeUtilities.Yearly;

/// <summary>What the store holds, as the year page needs it (read once per request).</summary>
public sealed record YearData(JsonNode? Config, Dictionary<string, List<Reading>> Readings, RowSet SensorHours);

/// <summary>One meter category (electricity, heating, the water meters) in the shown year. <c>Solar</c> is the solar fed into the home, only for electricity and only when it was measured.</summary>
public sealed record Tile(Category Category, YearFigures Figures, bool Running, decimal? SolarKwh, long? SolarFirst, IReadOnlyList<decimal> Prices, string NoComparison);

public sealed record MonthSeries(decimal[] Now, decimal[] Before);

public sealed record AveragesView(string? About, bool Running, bool WithSolar, IReadOnlyList<AverageResult> Items);

/// <summary>The house statement of a year: the real bill, the early state or the estimate (exactly one of <c>Real</c>, <c>Early</c>, <c>Forecast</c>).</summary>
public sealed record HouseView(int Year, HouseReal? Real, HouseEarly? Early, ForecastResult? Forecast, decimal? Fee, decimal? Paid);

public sealed record HouseReal(IReadOnlyList<NamedAmount> Lines, decimal? Paid, decimal Result, string? Due);

public sealed record HouseEarly(decimal? Plan, decimal? Paid, decimal? Fee);

/// <summary>The plan year: what leaves the account (<c>Total</c>) and, with a budget, the plan against the own use.</summary>
public sealed record PreviewView(int Year, PreviewResult Preview, decimal? Kwh, decimal? Electricity, decimal PowerPrice, IReadOnlyList<PaymentItem> Bills, decimal Total);

public sealed record MeterLast(Meter Meter, Reading? Last);

public sealed record CheckRow(string From, string To, decimal Meter, decimal Seen, decimal Rest);

/// <summary>The table "Zählerstände und Kontrolle".</summary>
public sealed record DetailsView(IReadOnlyList<MeterLast> Last, Expected? Guess, decimal? BaseFeePerMonth, IReadOnlyList<CheckRow> Check);

/// <summary>Everything the year page shows for one year, as numbers (the page only writes them).</summary>
public sealed record YearView(
    int Year, int ThisYear, IReadOnlyList<int> Years, PaymentsResult Payments, string? Supplier,
    IReadOnlyList<Tile> Tiles, PaybackResult? Payback, string? SolarSince, AveragesView? Averages,
    IReadOnlyDictionary<string, MonthSeries> Months, int PickedMonth,
    HouseView? House, PreviewView? Preview, DetailsView? Details)
{
    public bool IsPlan => Year > ThisYear;
}

/// <summary>
/// The year page of the cards (www/year-card.js) as a model: from the readings, the config and the sensor hours of the store and a clock, it builds every figure with the logic (docs/ARCHITECTURE.md sections 1, 4, 6).
/// Pure: no I/O, no clock of its own (<c>now</c> in ms), so a test feeds it the golden file.
/// </summary>
public static class YearModel
{
    /// <summary>Reads what the page needs from the store: the settings, every reading and the sensor hours. Null settings (before the first import) give null.</summary>
    public static async Task<YearData?> LoadAsync(IHomeStore store, CancellationToken ct)
    {
        var config = await store.ConfigAsync(ct);
        if (config is null) return null;
        return new YearData(config, await store.ReadingsAsync(ct), await store.SensorHoursAsync(ct));
    }

    /// <summary>The year the page shows when the address names none: this year.</summary>
    public static int DefaultYear(long now) => JsTime.LocalYear(now);

    /// <summary>A year of the address, or this year when it is not one the page offers.</summary>
    public static int ChooseYear(YearData data, int? asked, long now) => asked is { } y && Years(data, now).Contains(y) ? y : DefaultYear(now);

    /// <summary><c>years()</c> of the card: the years with readings (at most the last four), and the plan years with a budget.</summary>
    public static List<int> Years(YearData data, long now)
    {
        var thisYear = JsTime.LocalYear(now);
        var all = data.Readings.Values.SelectMany(l => l).Select(r => JsTime.LocalYear(r.Ms)).ToList();
        var first = Math.Max(Math.Min(thisYear, all.Count > 0 ? all.Min() : thisYear), thisYear - 3);
        var years = Enumerable.Range(first, thisYear - first + 1).ToList();
        if (J.Get(data.Config, "house", "years") is JsonObject entries)
            years.AddRange(entries.Select(kv => (Year: int.TryParse(kv.Key, out var y) ? y : 0, kv.Value)).Where(e => e.Year > thisYear && Money.PaidFor(e.Value) is not null).Select(e => e.Year).Order());
        return years;
    }

    /// <summary>Builds the page of <paramref name="year"/>. Throws <see cref="InvalidOperationException"/> when the config has no prices for a meter.</summary>
    public static YearView Build(YearData data, int year, long now, int? month = null)
    {
        var config = data.Config;
        var thisYear = JsTime.LocalYear(now);
        var set = Meters.MeterSet(config);
        var power = set.First(m => m.Id == "strom");
        var list = Year.Categories(config);
        var firstFull = (int)(J.Num(J.Get(config, "firstFullYear")) ?? 0);
        var payments = Money.Payments(config, data.Readings, now);
        var years = Years(data, now);
        var supplier = J.Str(J.Get(config, "power", "supplier"));
        // A plan year has no values of its own: it works with this year's (dataYear of the card).
        var rows = Rows.ForYear(Math.Min(year, thisYear), config, data.Readings, data.SensorHours);

        if (year > thisYear)
            return new YearView(year, thisYear, years, payments, supplier, [], null, null, null, new Dictionary<string, MonthSeries>(), 0, null, Preview(config, data, set, rows, year, now), null);

        var tiles = list.Select(c => TileOf(rows.Days, c, set.First(m => m.Id == c.Id), year, firstFull, thisYear)).ToList();
        var solarRows = Rows.SolarDays(config, data.Readings, data.SensorHours);
        var payback = Money.Payback(solarRows, config, power, now);
        var averages = J.Get(config, "average") is null ? null : AveragesOf(rows.Days, config, year, now, thisYear);
        var months = new Dictionary<string, MonthSeries> { ["euro"] = MonthsOf(rows.Days, [.. list.SelectMany(c => c.Cost)], year) };
        foreach (var c in list) months[c.Id] = MonthsOf(rows.Days, c.Use, year);
        return new YearView(year, thisYear, years, payments, supplier, tiles, payback, J.Id(J.Get(config, "solar", "since")), averages, months,
            Math.Clamp(month ?? (year == thisYear ? JsTime.LocalFields(now).Month0 : 11), 0, 11),
            House(config, data, year), null, Details(config, data, set, power, rows, year, now, thisYear));
    }

    private static MonthSeries MonthsOf(RowSet days, IReadOnlyList<Part> parts, int year) => new(Year.Months(days, parts, year), Year.Months(days, parts, year - 1));

    private static Tile TileOf(RowSet days, Category category, Meter meter, int year, int firstFull, int thisYear)
    {
        var f = Year.YearFiguresOf(days, category, year, firstFull);
        decimal? solarKwh = null;
        long? solarFirst = null;
        if (!f.None && category.Solar.Count > 0)
        {
            var solar = Year.YearFiguresOf(days, category.Solar, [], year);
            if (!solar.None && solar.Use > 0.5m) { solarKwh = solar.Use; solarFirst = solar.First; }
        }
        decimal At(long ms) => (meter.Prices.LastOrDefault(e => JsTime.Parse(e.From) <= ms) ?? meter.Prices[0]).Value;
        var prices = new[] { At(JsTime.Local(year, 0, 15)), At(JsTime.Local(year, 11, 15)) }.Distinct().ToList();
        var why = f.Cmp is not null ? "" : year - 1 < firstFull ? "notfull_before" : year < firstFull ? "notfull" : "noprev";
        return new Tile(category, f, year == thisYear, solarKwh, solarFirst, prices, why);
    }

    private static AveragesView AveragesOf(RowSet days, JsonNode? config, int year, long now, int thisYear)
    {
        var items = Year.Averages(days, config, year, now);
        return new AveragesView(J.Str(J.Get(config, "average", "about")), year == thisYear, J.Get(config, "power", "solar") is not null, items);
    }

    private static HouseView? House(JsonNode? config, YearData data, int year)
    {
        var entry = J.Get(config, "house", "years", year.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (entry is null) return null;
        var paid = Money.PaidFor(entry);
        var fee = J.Num(J.Get(entry, "fee"));
        if (J.Num(J.Get(entry, "result")) is { } result)
        {
            var lines = J.Items(J.Get(entry, "lines")).Select(l => new NamedAmount(J.Str(J.At(l, 0)) ?? "", J.Num(J.At(l, 1)) ?? 0)).ToList();
            return new HouseView(year, new HouseReal(lines, paid, result, J.Str(J.Get(entry, "due"))), null, null, fee, paid);
        }
        var f = Money.Forecast(config, data.Readings, year);
        if (f is null || f.Early) return new HouseView(year, null, new HouseEarly(J.Num(J.Get(entry, "plan")), paid, fee), null, fee, paid);
        return new HouseView(year, null, null, f, fee, paid);
    }

    private static PreviewView? Preview(JsonNode? config, YearData data, IReadOnlyList<Meter> set, YearRows rows, int year, long now)
    {
        var p = Money.Preview(config, data.Readings, year);
        if (p is null) return null;
        var power = set.First(m => m.Id == "strom");
        var kwh = Year.YearUse(rows.Days, Year.Categories(config)[0], JsTime.LocalYear(now), now);
        decimal? electricity = kwh is null ? null : Money.PowerCost(power, kwh.Value);
        // Bills that fall into this year: settled ones by due date, the estimate for the year before.
        var bills = Money.Payments(config, data.Readings, now).Items.Where(i => i.Due is not null ? i.Due.StartsWith(year.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal) : i.Expected == year).ToList();
        var total = p.Paid + (electricity ?? 0) + bills.Sum(i => i.Amount ?? 0);
        return new PreviewView(year, p, kwh, electricity, power.Prices[^1].Value, bills, total);
    }

    private static DetailsView Details(JsonNode? config, YearData data, IReadOnlyList<Meter> set, Meter power, YearRows rows, int year, long now, int thisYear)
    {
        var last = set.Select(m => new MeterLast(m, data.Readings.TryGetValue(m.Id, out var l) ? l.OrderBy(r => r.Ms).LastOrDefault() : null)).ToList();
        var readings = data.Readings.TryGetValue("strom", out var own) ? own : [];
        var guess = year == thisYear ? Series.Expected(power, readings, rows.Hours, now) : null;
        // The check only says something once the sensor on the main meter delivers values.
        var sensor = J.Id(J.Get(config, "power", "rawImport")) ?? J.Id(J.Get(config, "power", "import"));
        long sensorStart = sensor is not null && rows.Hours.Of(sensor).FirstOrDefault(h => h.Change > 0) is { } hour ? hour.Start : long.MaxValue;
        var check = power.Measured is null ? [] : Series.Intervals(power, readings, rows.Hours)
            .Where(i => JsTime.LocalYear(JsTime.Parse(i.To)) == year && JsTime.Parse(i.From) >= sensorStart).TakeLast(5).Reverse()
            .Select(i => new CheckRow(i.From, i.To, i.Meter, i.Seen, i.Rest)).ToList();
        var fee = power.Fixed.LastOrDefault(f => JsTime.Parse(f.From) <= JsTime.Local(year, 11, 15));
        return new DetailsView(last, guess, fee is null ? null : fee.Value * 365 / 12, check);
    }
}
