using System.Text.Json.Nodes;

namespace HomeUtilities.Logic;

/// <summary>An id of a statistic and its sign in a sum (feed-in counts minus).</summary>
public sealed record Part(string Id, int Sign);

/// <summary>A category of the year page: what it adds up (<c>Use</c>, <c>Cost</c>) and, for electricity, the solar fed into the home.</summary>
public sealed record Category(string Id, string Name, string Unit, bool House, IReadOnlyList<Part> Use, IReadOnlyList<Part> Cost, IReadOnlyList<Part> Solar);

public sealed record Comparison(long From, long To, decimal Now, decimal Before, decimal Cost, decimal CostBefore);

/// <summary>One category in one year. <c>None</c> when the year has no data. <c>First</c> and <c>Last</c> are local days (ms).</summary>
public sealed record YearFigures(bool None, long First, long Last, decimal Use, decimal Cost, Comparison? Cmp);

public sealed record AverageResult(string Name, IReadOnlyList<string> Meters, decimal PerYear, string? Source, IReadOnlyList<string> Old, string Unit, decimal You);

/// <summary>Ports <c>categories</c>, <c>yearFigures</c>, <c>yearUse</c>, <c>averages</c>, <c>months</c> and <c>latestFor</c> of <c>www/calc.js</c>. Rows: one row per day per statistic.</summary>
public static class Year
{
    public static List<Category> Categories(JsonNode? config)
    {
        var p = J.Get(config, "power");
        var devices = J.Items(J.Get(p, "devices")).ToList();
        List<Part> Parts(params (string? Id, int Sign)[] list) => [.. list.Where(x => !string.IsNullOrEmpty(x.Id)).Select(x => new Part(x.Id!, x.Sign))];
        Category Own(string id, string name) => new(id, name, "m³", true, Parts(("wasser:" + id, 1)), Parts(("wasser:" + id + "_kosten", 1)), []);
        var solar = J.Id(J.Get(p, "solar"));
        return
        [
            new("strom", "Strom", "kWh", false,
                Parts([("zaehler:strom", 1), (J.Id(J.Get(p, "import")), 1), (J.Id(J.Get(p, "export")), -1), .. devices.Select(d => (J.Id(J.Get(d, "use")), 1))]),
                Parts([("zaehler:strom_kosten", 1), (J.Id(J.Get(p, "importCost")), 1), (J.Id(J.Get(p, "exportCredit")), -1), .. devices.Select(d => (J.Id(J.Get(d, "cost")), 1))]),
                // What the household uses is more than what the meter counts: add the solar fed into the home. The meter and "use" are already net of feed-in.
                solar is null ? [] : [new Part(solar, 1)]),
            new("waerme", "Heizung", "kWh", true, Parts(("zaehler:waerme", 1)), Parts(("zaehler:waerme_kosten", 1)), []),
            Own("bad_warm", "Warmwasser"),
            Own("bad_kalt", "Kaltwasser Bad"),
            Own("keller", "Waschküche"),
        ];
    }

    private static decimal Total(RowSet rows, IReadOnlyList<Part> parts, long a, long b) =>
        parts.Sum(p => rows.Of(p.Id).Where(r => r.Start >= a && r.Start < b).Sum(r => p.Sign * r.Change));

    /// <summary>First and last day with data in a year, or null.</summary>
    private static (long First, long Last)? Span(RowSet rows, IReadOnlyList<Part> parts, int year)
    {
        long a = JsTime.Local(year, 0, 1), b = JsTime.Local(year + 1, 0, 1);
        long? first = null, last = null;
        foreach (var p in parts)
            foreach (var r in rows.Of(p.Id))
            {
                if (r.Start < a || r.Start >= b) continue;
                if (first is null || r.Start < first) first = r.Start;
                if (last is null || r.Start > last) last = r.Start;
            }
        return first is null ? null : (first.Value, last!.Value);
    }

    private static int Key(long ms) { var f = JsTime.LocalFields(ms); return f.Month0 * 100 + f.Day; }

    /// <summary>One category in one year, and the same calendar days of both years for the percentage. Years before <paramref name="firstFull"/> (moved in during the year) are not compared with.</summary>
    public static YearFigures YearFiguresOf(RowSet rows, Category category, int year, int firstFull = 0) => YearFiguresOf(rows, category.Use, category.Cost, year, firstFull);

    public static YearFigures YearFiguresOf(RowSet rows, IReadOnlyList<Part> use, IReadOnlyList<Part> cost, int year, int firstFull = 0)
    {
        if (Span(rows, use, year) is not { } own) return new YearFigures(true, 0, 0, 0, 0, null);
        long a = JsTime.Local(year, 0, 1), b = JsTime.Local(year + 1, 0, 1);
        var figures = new YearFigures(false, own.First, own.Last, Total(rows, use, a, b), Total(rows, cost, a, b), null);
        if (year - 1 < firstFull || Span(rows, use, year - 1) is not { } old) return figures;
        var from = Key(own.First) >= Key(old.First) ? own.First : old.First;
        var f = JsTime.LocalFields(from);
        if (f.Month0 == 0 && f.Day <= 7) from = JsTime.Local(year, 0, 1);
        var to = Key(own.Last) <= Key(old.Last) ? own.Last : old.Last;
        if (Key(to) <= Key(from)) return figures;
        var (fm, tf) = (JsTime.LocalFields(from), JsTime.LocalFields(to));
        decimal Window(int y, IReadOnlyList<Part> parts) => Total(rows, parts, JsTime.Local(y, fm.Month0, fm.Day), JsTime.Local(y, tf.Month0, tf.Day + 1));
        return figures with
        {
            Cmp = new Comparison(JsTime.Local(year, fm.Month0, fm.Day), JsTime.Local(year, tf.Month0, tf.Day), Window(year, use), Window(year - 1, use), Window(year, cost), Window(year - 1, cost)),
        };
    }

    /// <summary>A year's use against a typical household: the whole year, or for the running year the last 12 months of data. Null if the data does not reach that far back. <paramref name="today"/> is the clock in ms.</summary>
    public static decimal? YearUse(RowSet rows, Category category, int year, long today) => YearUse(rows, category.Use, year, today);

    private static decimal? YearUse(RowSet rows, IReadOnlyList<Part> use, int year, long today)
    {
        if (Span(rows, use, year) is not { } own) return null;
        var running = year == JsTime.LocalYear(today);
        var last = JsTime.LocalFields(own.Last);
        var end = running ? JsTime.Local(year, last.Month0, last.Day + 1) : JsTime.Local(year + 1, 0, 1);
        var e = JsTime.LocalFields(end);
        var start = JsTime.Local(e.Year - 1, e.Month0, e.Day);
        var before = Span(rows, use, JsTime.LocalYear(start));
        if (before is null || before.Value.First > start + 7 * JsTime.DayMs) return null;
        return Total(rows, use, start, end);
    }

    /// <summary><c>config.average.items</c>: [{name, meters: [category ids], perYear, source}] against the use of this home.</summary>
    public static List<AverageResult> Averages(RowSet rows, JsonNode? config, int year, long today)
    {
        var firstFull = (int)(J.Num(J.Get(config, "firstFullYear")) ?? 0);
        if (year < firstFull) return [];
        var list = Categories(config);
        var result = new List<AverageResult>();
        foreach (var item in J.Items(J.Get(config, "average", "items")))
        {
            var old = new List<string>();
            // A typical household counts everything it uses, so solar belongs to our side of the comparison.
            var parts = J.Items(J.Get(item, "meters")).Select(id => list.First(c => c.Id == J.Str(id)))
                .Select(c => (c.Name, c.Unit, Use: (IReadOnlyList<Part>)[.. c.Use, .. c.Solar])).ToList();
            var values = new List<decimal?>();
            for (var i = 0; i < parts.Count; i++)
            {
                var c = parts[i];
                var now = YearUse(rows, c.Use, year, today);
                // One meter of several without a photo this year (the cellar): count its year before and say so.
                if (now is not null || i == 0 || Span(rows, c.Use, year) is not null) { values.Add(now); continue; }
                var before = year - 1 >= firstFull ? YearUse(rows, c.Use, year - 1, today) : null;
                if (before is not null) old.Add(c.Name);
                values.Add(before);
            }
            if (values.Any(v => v is null)) continue;
            result.Add(new AverageResult(J.Str(J.Get(item, "name")) ?? "", [.. J.Items(J.Get(item, "meters")).Select(x => J.Str(x) ?? "")], J.Num(J.Get(item, "perYear")) ?? 0, J.Str(J.Get(item, "source")), old, parts[0].Unit, values.Sum(v => v!.Value)));
        }
        return result;
    }

    /// <summary>The twelve months of a year (January first) for the given parts.</summary>
    public static decimal[] Months(RowSet rows, IReadOnlyList<Part> parts, int year) =>
        [.. Enumerable.Range(0, 12).Select(m => Total(rows, parts, JsTime.Local(year, m, 1), JsTime.Local(year, m + 1, 1)))];

    /// <summary>The last reading of each meter that still belongs to the year (a photo in early January counts as its end). Null for a meter without one.</summary>
    public static Dictionary<string, Reading?> LatestFor(int year, Dictionary<string, List<Reading>> meters)
    {
        var end = JsTime.Local(year + 1, 0, 10);
        return meters.ToDictionary(m => m.Key, m => m.Value.OrderBy(r => r.Ms).LastOrDefault(r => r.Ms < end));
    }
}
