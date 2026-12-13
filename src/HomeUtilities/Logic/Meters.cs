using System.Text.Json.Nodes;

namespace HomeUtilities.Logic;

/// <summary>A price (or a daily fee) from a date on: <c>["2026-01-01", 0.34]</c> in the config.</summary>
public sealed record PriceEntry(string From, decimal Value);

public sealed record Limit(decimal Min, decimal PerDay);

/// <summary>The sensors of the electricity meter: what they add to the meter and what they take off (feed-in).</summary>
public sealed record Measured(IReadOnlyList<string> Add, IReadOnlyList<string> Less);

/// <summary>A meter with its prices. <c>Until</c>, <c>Minus</c> and <c>Measured</c> are set only for the electricity meter once sensors count (<c>power.sensorSince</c>).</summary>
public sealed record Meter(string Id, string Name, string Kind, string Statistic, string Label, string Unit, string UnitClass, string Source, Limit Limit, string? Note = null)
{
    public IReadOnlyList<PriceEntry> Prices { get; init; } = [];
    public IReadOnlyList<PriceEntry> Fixed { get; init; } = [];
    public string? Until { get; init; }
    public IReadOnlyList<string>? Minus { get; init; }
    public Measured? Measured { get; init; }
}

/// <summary>Ports <c>METERS</c> and <c>meterSet</c> of <c>www/calc.js</c>.</summary>
public static class Meters
{
    private static Meter Water(string id, string name, string kind) => new(id, name, kind, "wasser:" + id, "Wasser " + name, "m³", "volume", "water", new Limit(1, 0.4m));

    /// <summary><c>METERS</c>: the five meters, without prices.</summary>
    public static IReadOnlyList<Meter> All { get; } =
    [
        Water("bad_kalt", "Bad kalt", "kalt"),
        Water("bad_warm", "Bad warm", "warm"),
        Water("keller", "Keller (Waschmaschine)", "kalt"),
        new("waerme", "Heizung", "waerme", "zaehler:waerme", "Fernwärme Heizung", "kWh", "energy", "gas", new Limit(50, 40)),
        // Electricity: sensors count since config.power.sensorSince. From then on this statistic only adds what the meter shows beyond the sensors and the base fee.
        new("strom", "Strom", "strom", "zaehler:strom", "Strom laut Zähler (Rest, Grundpreis)", "kWh", "energy", "grid", new Limit(50, 25),
            "Wird laufend gemessen; jedes Foto stellt den Stand richtig"),
    ];

    /// <summary><c>meterSet</c>: the meters with the prices (and, for electricity, the sensors) of this home. Throws "Preise fehlen für …" when a meter has no price.</summary>
    public static IReadOnlyList<Meter> MeterSet(JsonNode? config)
    {
        var result = new List<Meter>();
        foreach (var m in All)
        {
            var price = J.Get(config, "prices", m.Id);
            if (J.Arr(J.Get(price, "unit")) is not { Count: > 0 } unit) throw new InvalidOperationException("Preise fehlen für " + m.Name);
            var meter = m with { Prices = Entries(unit), Fixed = Entries(J.Arr(J.Get(price, "day"))) };
            var p = J.Get(config, "power");
            if (m.Id == "strom" && J.Id(J.Get(p, "sensorSince")) is { } since)
            {
                var devices = J.Items(J.Get(p, "devices")).Select(d => J.Id(J.Get(d, "use"))).OfType<string>().ToList();
                // The import slot stays when there is none (empty): the last entry of Add is the import, and the forecast looks only at that one.
                var add = devices.Concat([J.Id(J.Get(p, "rawImport")) ?? J.Id(J.Get(p, "import")) ?? ""]).ToList();
                var less = new[] { J.Id(J.Get(p, "rawExport")) ?? J.Id(J.Get(p, "export")) }.OfType<string>().ToList();
                // Raw sensors for the check against the meter; they may reach further back than the ones the dashboard counts.
                meter = meter with { Until = since, Minus = devices, Measured = new Measured(add, less) };
            }
            result.Add(meter);
        }
        return result;
    }

    internal static IReadOnlyList<PriceEntry> Entries(JsonArray? list) =>
        list is null ? [] : list.Select(x => new PriceEntry(J.Str(J.At(x, 0)) ?? "", J.Num(J.At(x, 1)) ?? 0)).ToList();
}
