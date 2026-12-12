using System.Text.Json.Nodes;

namespace HomeUtilities.Logic;

/// <summary>The day rows and hour rows of a year, as the card gets them from the recorder.</summary>
public sealed record YearRows(RowSet Days, RowSet Hours);

/// <summary>
/// Builds the rows the card gets from Home Assistant's recorder today, from readings and imported sensor hours. The year page passes exactly these windows (never the whole history),
/// because <c>averages</c>, <c>expected</c>, <c>intervals</c> and the check table depend on them.
/// </summary>
public static class Rows
{
    /// <summary>
    /// The rows for one year. Days: [1 Jan of year-1, 1 Jan of year+1) for every id of <see cref="Year.Categories"/> (www/year-card.js, fetch: <c>stats(new Date(year - 1, 0, 1), new Date(year + 1, 0, 1), ids, "day")</c>).
    /// Hours: [1 Dec of year-1, 10 Jan of year+1) for the sensors of the electricity meter (same function: <c>new Date(year - 1, 11, 1)</c> to <c>new Date(year + 1, 0, 10)</c>), only when the meter has sensors.
    /// </summary>
    public static YearRows ForYear(int year, JsonNode? config, Dictionary<string, List<Reading>> readings, RowSet sensorHours)
    {
        var all = AllDays(config, readings, sensorHours);
        var ids = Year.Categories(config).SelectMany(c => c.Use.Concat(c.Cost).Concat(c.Solar)).Select(p => p.Id).Distinct();
        var days = new RowSet();
        var (dayFrom, dayTo) = (JsTime.Local(year - 1, 0, 1), JsTime.Local(year + 1, 0, 1));
        foreach (var id in ids)
            if (Within(all.Of(id), dayFrom, dayTo) is { Count: > 0 } rows) days[id] = rows;

        var hours = new RowSet();
        var power = Meters.MeterSet(config).First(m => m.Id == "strom");
        if (power.Measured is { } seen)
        {
            var (hourFrom, hourTo) = (JsTime.Local(year - 1, 11, 1), JsTime.Local(year + 1, 0, 10));
            foreach (var id in seen.Add.Concat(seen.Less))
                if (Within(sensorHours.Of(id), hourFrom, hourTo) is { Count: > 0 } rows) hours[id] = rows;
        }
        return new YearRows(days, hours);
    }

    /// <summary>The solar day rows from 2020-01-01 on (www/year-card.js, load: <c>start_time: new Date(2020, 0, 1)</c>, no end), for <c>config.power.solar</c>; empty without a solar statistic.</summary>
    public static RowSet SolarDays(JsonNode? config, Dictionary<string, List<Reading>> readings, RowSet sensorHours)
    {
        var result = new RowSet();
        if (J.Id(J.Get(config, "power", "solar")) is not { } id || J.Get(config, "solar") is null) return result;
        var from = JsTime.Local(2020, 0, 1);
        var rows = AllDays(config, readings, sensorHours).Of(id).Where(r => r.Start >= from).ToList();
        if (rows.Count > 0) result[id] = rows;
        return result;
    }

    private static List<Row> Within(IReadOnlyList<Row> list, long a, long b) => [.. list.Where(r => r.Start >= a && r.Start < b)];

    /// <summary>Day rows of every statistic, over all of the history: the meters' usage and cost, and the sensors.</summary>
    private static RowSet AllDays(JsonNode? config, Dictionary<string, List<Reading>> readings, RowSet sensorHours)
    {
        var all = new RowSet();
        foreach (var meter in Meters.MeterSet(config))
        {
            if (!readings.TryGetValue(meter.Id, out var list) || list.Count == 0) continue;
            var stats = Series.Statistics(meter, list, sensorHours);
            all[stats.UsageId] = DaysOfPoints(stats.Usage);
            all[stats.CostId] = DaysOfPoints(stats.Cost);
        }
        foreach (var (id, hours) in sensorHours)
            if (hours.Count > 0) all[id] = DaysOfHours(hours);
        return all;
    }

    /// <summary>A day row exists only for a local day with at least one point. Its change is the last sum in that day minus the last sum before the day starts (days after a replaced meter have no noon points, so "the day before" would be wrong); no sum before means 0.</summary>
    public static List<Row> DaysOfPoints(IReadOnlyList<Point> points)
    {
        var result = new List<Row>();
        decimal before = 0;
        long? day = null;
        decimal last = 0;
        foreach (var p in points)
        {
            var d = JsTime.DayStart(p.StartMs);
            if (day is not null && d != day) { result.Add(new Row(day.Value, last - before)); before = last; }
            day = d;
            last = p.Sum;
        }
        if (day is not null) result.Add(new Row(day.Value, last - before));
        return result;
    }

    /// <summary>The day rows of a sensor are the sum of its hours per local day.</summary>
    public static List<Row> DaysOfHours(IReadOnlyList<Row> hours) =>
        [.. hours.GroupBy(h => JsTime.DayStart(h.Start)).OrderBy(g => g.Key).Select(g => new Row(g.Key, g.Sum(h => h.Change)))];
}
