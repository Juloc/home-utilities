using HomeUtilities.Logic;

namespace HomeUtilities.Data.Import;

/// <summary>One difference: the app's year total of a statistic against Home Assistant's day rows of the file.</summary>
public sealed record RowDiff(string Id, int Year, decimal App, decimal HomeAssistant)
{
    public decimal Difference => App - HomeAssistant;
}

/// <summary>The outcome of the row check: <see cref="Skipped"/> says why it could not run (no settings, prices missing, no day rows in the file); else the differences above <see cref="Limit"/>.</summary>
public sealed record RowCheckResult(string? Skipped, int Ids, int Totals, IReadOnlyList<RowDiff> Differences);

/// <summary>
/// The check that the app's port of the card's calculation gives what Home Assistant's own statistics give (ARCHITECTURE section 5): for every <c>categories()</c> id and every year, the app's year total of the day rows
/// (<see cref="Rows.ForYear"/>, built from the readings and sensor hours as they will be after the import) against the sum of the file's day rows of Home Assistant. Every difference above <see cref="Limit"/> is listed.
/// </summary>
public static class RowCheck
{
    public const decimal Limit = 0.01m;

    public static RowCheckResult Run(System.Text.Json.Nodes.JsonNode? config, Dictionary<string, List<Reading>> readings, RowSet sensorHours, IReadOnlyDictionary<string, List<Pair>> haDays)
    {
        if (config is null) return new RowCheckResult("no_config", 0, 0, []);
        if (haDays.Values.All(l => l is not { Count: > 0 })) return new RowCheckResult("no_days", 0, 0, []);
        List<string> ids;
        try { ids = [.. Year.Categories(config).SelectMany(c => c.Use.Concat(c.Cost).Concat(c.Solar)).Select(p => p.Id).Distinct()]; Meters.MeterSet(config); }
        catch (InvalidOperationException) { return new RowCheckResult("no_prices", 0, 0, []); }

        var ha = new Dictionary<(string Id, int Year), decimal>();
        foreach (var id in ids)
            foreach (var p in haDays.TryGetValue(id, out var list) && list is not null ? list : [])
                ha[(id, JsTime.LocalYear(p.Start))] = ha.GetValueOrDefault((id, JsTime.LocalYear(p.Start))) + p.Change;
        var years = ha.Keys.Select(k => k.Year).Distinct().Order().ToList();
        if (years.Count == 0) return new RowCheckResult("no_days", 0, 0, []);
        // every year from the first to the last year of Home Assistant's rows; the app's rows of those years are the other side
        var diffs = new List<RowDiff>();
        var totals = 0;
        for (var year = years[0]; year <= years[^1]; year++)
        {
            var days = Rows.ForYear(year, config, readings, sensorHours).Days;
            var (a, b) = (JsTime.Local(year, 0, 1), JsTime.Local(year + 1, 0, 1));
            foreach (var id in ids)
            {
                var app = days.Of(id).Where(r => r.Start >= a && r.Start < b).Sum(r => r.Change);
                var other = ha.GetValueOrDefault((id, year));
                var hasRows = ha.ContainsKey((id, year)) || days.Of(id).Any(r => r.Start >= a && r.Start < b);
                if (!hasRows) continue;
                totals++;
                if (Math.Abs(app - other) > Limit) diffs.Add(new RowDiff(id, year, app, other));
            }
        }
        return new RowCheckResult(null, ids.Count, totals, diffs);
    }
}
