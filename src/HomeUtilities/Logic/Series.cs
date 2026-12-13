namespace HomeUtilities.Logic;

/// <summary>A statistic point: the hour it starts (ms) and the state and sum there. <c>Start</c> is the ISO string the recorder uses.</summary>
public sealed record Point(long StartMs, decimal State, decimal Sum)
{
    public string Start => JsTime.Iso(StartMs);

    public static Point At(string start, decimal state, decimal sum) => new(JsTime.Parse(start), state, sum);
}

/// <summary>A row of the recorder: the start (ms) of a day or an hour and what changed in it.</summary>
public sealed record Row(long Start, decimal Change);

/// <summary>Rows per statistic id (<c>{statistic_id: [{start, change}]}</c> in the JavaScript). A missing id is an empty list.</summary>
public sealed class RowSet : Dictionary<string, List<Row>>
{
    public IReadOnlyList<Row> Of(string id) => TryGetValue(id, out var list) ? list : [];
}

/// <summary>The meter as seen between two readings.</summary>
public sealed record Interval(string From, string To, decimal Meter, decimal Seen, decimal Rest);

/// <summary>The "virtual meter": what the dial should show now.</summary>
public sealed record Expected(decimal Value, string Since, decimal Use, decimal Factor);

/// <summary>The statistics of one meter: usage and cost points with their statistic ids.</summary>
public sealed record MeterStatistics(string UsageId, IReadOnlyList<Point> Usage, string CostId, IReadOnlyList<Point> Cost);

/// <summary>
/// Ports <c>round</c>, <c>series</c>, <c>costs</c>, <c>without</c>, <c>measured</c>, <c>intervals</c>, <c>expected</c>, <c>takeover</c> and <c>statistics</c> (usage and cost points only) of <c>www/calc.js</c>.
/// <c>series</c> is <see cref="Of"/>.
/// </summary>
public static class Series
{
    public static decimal Round(decimal n) => JsTime.Round(n);

    /// <summary>Statistic points: one per day at noon between two readings (consumption spread evenly) and one at each reading. "neu" marks a replaced meter: no consumption is counted for the jump.</summary>
    public static List<Point> Of(IEnumerable<Reading> readings)
    {
        var sorted = readings.OrderBy(r => r.Ms).ToList();
        var points = new SortedDictionary<long, Point>();
        void Put(long ms, decimal state, decimal sum) => points[ms] = new Point(ms, Round(state), Round(sum));
        decimal total = 0;
        for (var i = 0; i < sorted.Count; i++)
        {
            var r = sorted[i];
            var to = r.Ms;
            var prev = i > 0 ? sorted[i - 1] : null;
            var delta = prev is not null && !r.Neu ? r.V - prev.V : 0;
            if (prev is not null && !r.Neu)
            {
                var from = prev.Ms;
                var f = JsTime.LocalFields(from);
                // every local day at noon, starting with the day of the previous reading
                for (var day = 0; ; day++)
                {
                    var at = JsTime.Local(f.Year, f.Month0, f.Day + day, 12);
                    if (at >= to) break;
                    if (at <= from) continue;
                    var part = (at - from) / (decimal)(to - from);
                    if (JsTime.Hour(at) < JsTime.Hour(to)) Put(JsTime.Hour(at), prev.V + part * delta, total + part * delta);
                }
            }
            total += delta;
            Put(JsTime.Hour(to), r.V, total);
        }
        return [.. points.Values];
    }

    private static PriceEntry? At(IReadOnlyList<PriceEntry> table, long ms) => table.LastOrDefault(e => JsTime.Parse(e.From) <= ms);

    /// <summary>Costs from usage points: the price valid at each point (the first one before any), and a fixed fee per day from its start on.</summary>
    public static List<Point> Costs(IReadOnlyList<Point> points, IReadOnlyList<PriceEntry> prices, IReadOnlyList<PriceEntry>? fixedFees = null)
    {
        fixedFees ??= [];
        decimal sum = 0, total = 0;
        long? then = null;
        var result = new List<Point>();
        foreach (var p in points)
        {
            total += (p.Sum - sum) * (At(prices, p.StartMs) ?? prices[0]).Value;
            var fee = At(fixedFees, p.StartMs);
            if (fee is not null && then is not null) total += fee.Value * (p.StartMs - Math.Max(then.Value, JsTime.Parse(fixedFees[0].From))) / JsTime.DayMs;
            sum = p.Sum;
            then = p.StartMs;
            result.Add(new Point(p.StartMs, Round(total), Round(total)));
        }
        return result;
    }

    /// <summary>Take out what other Energy sources already count (<paramref name="used"/>: their rows).</summary>
    public static List<Reading> Without(IReadOnlyList<Reading> readings, IReadOnlyList<Row> used)
    {
        if (used.Count == 0 || readings.Count == 0) return [.. readings];
        var first = readings.Min(r => r.Ms);
        return [.. readings.Select(r =>
        {
            var t = r.Ms;
            var other = used.Where(u => u.Start >= first && u.Start < t).Sum(u => u.Change);
            return r with { V = Round(r.V - other) };
        })];
    }

    private static decimal Between(RowSet used, IEnumerable<string> ids, long a, long b) =>
        ids.Sum(id => used.Of(id).Where(u => u.Start >= a && u.Start < b).Sum(u => u.Change));

    /// <summary>What the sensors of the meter saw between two instants: the sensors that add, minus those that take off.</summary>
    public static decimal Measured(Meter meter, RowSet used, long a, long b)
    {
        var m = meter.Measured ?? throw new InvalidOperationException("The meter has no sensors");
        return Between(used, m.Add, a, b) - Between(used, m.Less, a, b);
    }

    /// <summary>Between two readings: what the meter counted against what the sensors saw.</summary>
    public static List<Interval> Intervals(Meter meter, IEnumerable<Reading> readings, RowSet used)
    {
        var sorted = readings.OrderBy(r => r.Ms).ToList();
        return [.. sorted.Skip(1).Select((q, i) =>
        {
            var p = sorted[i];
            var seen = Measured(meter, used, p.Ms, q.Ms);
            return new Interval(p.T, q.T, Round(q.V - p.V), Round(seen), Round(q.V - p.V - seen));
        })];
    }

    /// <summary>The "virtual meter": the last photo plus what the sensors saw since, corrected by how far meter and sensors were apart in the last intervals. Null without a photo or sensor values.</summary>
    public static Expected? Expected(Meter meter, IEnumerable<Reading> readings, RowSet used, long now)
    {
        var sorted = readings.OrderBy(r => r.Ms).ToList();
        var last = sorted.LastOrDefault();
        if (meter.Measured is null || last is null) return null;
        long? first = meter.Measured.Add.Count > 0 && used.Of(meter.Measured.Add[^1]).Count > 0 ? used.Of(meter.Measured.Add[^1])[0].Start : null;
        var since = Measured(meter, used, last.Ms, now);
        if (first is null || !(Math.Abs(since) > 0)) return null;
        var known = Intervals(meter, sorted, used).Where(i => JsTime.Parse(i.From) >= first - JsTime.DayMs && i.Seen > 0).TakeLast(3).ToList();
        var seen = known.Sum(i => i.Seen);
        var factor = seen > 0 ? Math.Min(1.15m, Math.Max(0.9m, known.Sum(i => i.Meter) / seen)) : 1;
        return new Expected(Round(last.V + since * factor), last.T, Round(since * factor), factor);
    }

    /// <summary>A meter whose consumption a sensor takes over at <c>Until</c>: before that the meter itself (without the sources of their own), afterwards only what the meter shows beyond all sensors.</summary>
    public static List<Point> Takeover(Meter meter, IEnumerable<Reading> readings, RowSet used)
    {
        List<Reading> Own(IReadOnlyList<Reading> list) => Without(list, (meter.Minus ?? []).SelectMany(used.Of).ToList());
        var sorted = readings.OrderBy(r => r.Ms).ToList();
        var edge = JsTime.Hour(JsTime.Parse(meter.Until!)) - JsTime.HourMs;
        var before = sorted.Where(r => r.Ms <= edge).ToList();
        var later = sorted.Where(r => r.Ms > edge).ToList();
        var p = before.LastOrDefault();
        if (p is null || later.Count == 0) return Of(Own(before));
        var q = later[0];
        long from = p.Ms, to = q.Ms;
        var rest = q.V - p.V - Measured(meter, used, from, to);
        var at = new Reading(JsTime.Iso(edge), Round(p.V + Measured(meter, used, from, edge) + rest * (edge - from) / (to - from)));
        var stats = Of(Own([.. before, at]));
        var end = stats[^1].Sum;
        decimal extra = 0;
        var gaps = new List<Reading> { new(at.T, 0) };
        for (var i = 0; i < later.Count; i++)
        {
            var b = later[i];
            var a = i > 0 ? later[i - 1] : at;
            // Both ways: sensors that saw too much are taken back, so the total always ends at the meter.
            extra += b.V - a.V - Measured(meter, used, a.Ms, b.Ms);
            gaps.Add(new Reading(b.T, Round(extra)));
        }
        var tail = Of(gaps).Skip(1).Select(x => new Point(x.StartMs, Round(end + x.Sum), Round(end + x.Sum)));
        return [.. stats, .. tail.Where(x => x.StartMs > edge)];
    }

    /// <summary>Usage and cost points of one meter (the Energy dashboard entry is not ported).</summary>
    public static MeterStatistics Statistics(Meter meter, IEnumerable<Reading> readings, RowSet? used = null)
    {
        used ??= [];
        var list = readings.ToList();
        var stats = meter.Until is not null ? Takeover(meter, list, used) : Of(list);
        var parts = meter.Statistic.Split(':');
        return new MeterStatistics(meter.Statistic, stats, $"{parts[0]}:{parts[1]}_kosten", Costs(stats, meter.Prices, meter.Fixed));
    }
}
