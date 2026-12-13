using System.Text.Json;
using System.Text.Json.Nodes;
using HomeUtilities.Logic;

namespace HomeUtilities.Tests;

/// <summary>
/// The golden file: made-up inputs and the results of every function of www/calc.js (ha-zaehler, cli/golden.mjs, TZ=Europe/Berlin, clock frozen at 2026-12-11 12:00).
/// A C# result is turned into JSON the same way and compared field by field: numbers within a tolerance, everything else exactly.
/// </summary>
internal static class GoldenFile
{
    public const decimal ValueTol = 0.001m;
    public const decimal MoneyTol = 0.01m;

    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static readonly JsonNode Root = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "golden.json")))!;

    public static JsonNode Config => Root["config"]!.DeepClone();

    public static long Now => Root["now"]!.GetValue<long>();

    public static Dictionary<string, List<Reading>> Readings { get; } = Root["readings"]!.AsObject()
        .ToDictionary(kv => kv.Key, kv => kv.Value!.AsArray().Select(r => new Reading(r!["t"]!.GetValue<string>(), r["v"]!.GetValue<decimal>(), r["neu"]?.GetValue<bool>() ?? false)).ToList());

    public static RowSet SensorHours { get; } = ToRowSet(Root["sensorHours"]!.AsObject().ToDictionary(kv => kv.Key, kv => kv.Value!.AsArray().Select(h => new Row(h!["start"]!.GetValue<long>(), h["change"]!.GetValue<decimal>())).ToList()));

    public static RowSet ToRowSet(Dictionary<string, List<Row>> rows)
    {
        var set = new RowSet();
        foreach (var (id, list) in rows) set[id] = list;
        return set;
    }

    /// <summary>Points as the golden file stores them: [start (ms), state, sum].</summary>
    public static object[][] Dots(IEnumerable<Point> points) => [.. points.Select(p => new object[] { p.StartMs, p.State, p.Sum })];

    /// <summary>Rows as the golden file stores them: [start (ms), change].</summary>
    public static Dictionary<string, object[][]> Dots(RowSet rows) => rows.ToDictionary(kv => kv.Key, kv => kv.Value.Select(r => new object[] { r.Start, r.Change }).ToArray());

    /// <summary>Compares the golden value <paramref name="expected"/> with a C# result. Fields only the C# side has are ignored; a field the golden has and the result lacks fails.</summary>
    public static void Same(JsonNode? expected, object? actual, decimal tolerance, string what)
    {
        var node = actual is JsonNode n ? n : JsonSerializer.SerializeToNode(actual, Options);
        Compare(expected, node, tolerance, what);
    }

    /// <summary>Like <see cref="Same"/> for payback: the day it will be paid back is compared to the minute (decimal division and JavaScript's floating point differ by milliseconds).</summary>
    public static JsonNode? ToMinutes(JsonNode? node)
    {
        if (node is JsonObject o && o["done"] is { } done) o["done"] = Math.Floor(done.GetValue<decimal>() / 60000);
        return node;
    }

    private static DateTimeOffset? Instant(JsonValue v) =>
        v.TryGetValue<string>(out var s) && s.Length >= 20 && s[10] == 'T'
        && DateTimeOffset.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var t)
            ? t : null;

    private static void Compare(JsonNode? expected, JsonNode? actual, decimal tolerance, string path)
    {
        switch (expected)
        {
            case null:
                Assert.True(actual is null, $"{path}: expected null, got {actual?.ToJsonString()}");
                break;
            case JsonObject eo:
                var ao = Assert.IsType<JsonObject>(actual, exactMatch: false);
                foreach (var (key, value) in eo)
                {
                    ao.TryGetPropertyValue(key, out var a);
                    Compare(value, a, tolerance, path + "." + key);
                }
                break;
            case JsonArray ea:
                var aa = Assert.IsType<JsonArray>(actual, exactMatch: false);
                Assert.True(ea.Count == aa.Count, $"{path}: expected {ea.Count} items, got {aa.Count}");
                for (var i = 0; i < ea.Count; i++) Compare(ea[i], aa[i], tolerance, $"{path}[{i}]");
                break;
            case JsonValue ev when ev.TryGetValue<decimal>(out var d):
                Assert.True(actual is JsonValue av && av.TryGetValue<decimal>(out var x) && Math.Abs(d - x) <= tolerance, $"{path}: expected {d}, got {actual?.ToJsonString() ?? "nothing"}");
                break;
            case JsonValue ev when Instant(ev) is { } e:
                // JavaScript writes "…00.000Z", C# "…Z": an ISO time is compared as an instant, not as text.
                Assert.True(actual is JsonValue av2 && Instant(av2) == e, $"{path}: expected {ev.ToJsonString()}, got {actual?.ToJsonString() ?? "nothing"}");
                break;
            case JsonValue ev:
                Assert.True(actual is JsonValue && actual.ToJsonString() == ev.ToJsonString(), $"{path}: expected {ev.ToJsonString()}, got {actual?.ToJsonString() ?? "nothing"}");
                break;
        }
    }
}

/// <summary>The sample config of ha-zaehler (test/sample.mjs) and small helpers of the ported JavaScript tests.</summary>
internal static class Sample
{
    private const string Json = """
    {
      "prices": {
        "strom": { "unit": [["2024-01-01", 0.3]], "day": [["2024-01-01", 0.5]] },
        "waerme": { "unit": [["2024-01-01", 0.2]], "day": [["2024-01-01", 1]] },
        "bad_kalt": { "unit": [["2024-01-01", 5]], "day": [["2024-01-01", 0.1]] },
        "bad_warm": { "unit": [["2024-01-01", 14]], "day": [["2024-01-01", 0.1]] },
        "keller": { "unit": [["2024-01-01", 5]] }
      },
      "power": { "sensorSince": "2026-08-01T00:00:00Z", "supplier": "Beispielstrom", "import": "sensor.import", "export": "sensor.export", "solar": "sensor.solar",
        "importCost": "sensor.import_cost", "exportCredit": "sensor.export_credit", "devices": [{ "use": "sensor.washer", "cost": "sensor.washer_cost" }] },
      "average": { "about": "2 Personen, 70 m²", "items": [
        { "name": "Strom", "meters": ["strom"], "perYear": 1900, "source": "Beispielwert" },
        { "name": "Wasser zusammen", "meters": ["bad_kalt", "bad_warm", "keller"], "perYear": 90, "source": "Beispielwert" }
      ] },
      "solar": { "items": [["Module", 400], ["Speicher", 300]] },
      "house": { "cellarGuess": 2, "years": {
        "2025": { "paid": 1100, "result": 321.5, "due": "2026-12-28", "lines": [["Heizung und Wasser", 600], ["Haus", 800]],
          "read": { "date": "2025-12-05", "waerme": 2000, "bad_kalt": 80, "bad_warm": 30, "keller": 5 },
          "bill": { "price": { "heat": 0.2, "warm": 9, "water": 5 }, "fixed": { "heat": 100, "warm": 10, "water": 20 }, "house": 800, "reserve": 400 } },
        "2026": { "fee": 100 },
        "2027": { "fee": 150, "plan": 1800, "house": 900, "reserve": 400, "lines": [["Heizung und Wasser", 500], ["Haus", 900], ["Rücklage", 400]] }
      } }
    }
    """;

    public static JsonNode Config => JsonNode.Parse(Json)!;

    public static Reading R(string t, decimal v, bool neu = false) => new(t, v, neu);

    /// <summary>A day row at local midnight: <c>new Date(y, mo, d)</c> (month from 0).</summary>
    public static Row Day(int y, int mo, int d, decimal change) => new(JsTime.Local(y, mo, d), change);

    public static RowSet Rows(params (string Id, Row[] Rows)[] list)
    {
        var set = new RowSet();
        foreach (var (id, rows) in list) set[id] = [.. rows];
        return set;
    }

    /// <summary>One row per day from the first to the last local day (both included), each with the same change.</summary>
    public static Row[] EveryDay(string from, string to, decimal change)
    {
        var rows = new List<Row>();
        for (var ms = JsTime.Parse(from); ms <= JsTime.Parse(to); )
        {
            rows.Add(new Row(ms, change));
            var f = JsTime.LocalFields(ms);
            ms = JsTime.Local(f.Year, f.Month0, f.Day + 1, f.Hour);
        }
        return [.. rows];
    }

    public static Meter Power(JsonNode? config = null) => Meters.MeterSet(config ?? Config).First(m => m.Id == "strom");

    public static Meter Meter(string id, JsonNode? config = null) => Meters.MeterSet(config ?? Config).First(m => m.Id == id);
}
