using System.Text.Json.Nodes;
using HomeUtilities.Logic;
using static HomeUtilities.Tests.GoldenFile;

namespace HomeUtilities.Tests;

/// <summary>Every function of the table in docs/ARCHITECTURE.md section 4 against the golden file made from www/calc.js.</summary>
public class GoldenTests
{
    private static readonly int[] Years = [2025, 2026, 2027];
    private static JsonNode Year(int year) => Root["years"]![year.ToString()]!;

    public static TheoryData<int> YearData => new(Years);

    private static YearRows RowsOf(int year) => Rows.ForYear(year, Config, Readings, SensorHours);

    [Fact]
    public void The_golden_file_is_the_frozen_Berlin_one()
    {
        Assert.Equal("Europe/Berlin", Root["tz"]!.GetValue<string>());
        Assert.Equal(JsTime.Local(2026, 11, 11, 12), Now);
    }

    // ---- Meters.cs
    [Fact] public void METERS() => Same(Root["baseMeters"], Meters.All, ValueTol, "baseMeters");

    [Fact] public void MeterSet() => Same(Root["meters"], Meters.MeterSet(Config), ValueTol, "meters");

    // ---- Checks.cs
    [Fact]
    public void ParseValue()
    {
        foreach (var c in Root["parseValue"]!.AsArray())
            Same(c!["result"], Checks.ParseValue(c["input"]?.GetValue<string>()), ValueTol, "parseValue " + c["input"]);
    }

    [Fact]
    public void NormSerial()
    {
        foreach (var c in Root["normSerial"]!.AsArray())
            Assert.Equal(c!["result"]!.GetValue<string>(), Checks.NormSerial(c["input"]?.GetValue<string>()));
    }

    [Fact]
    public void Check()
    {
        foreach (var c in Root["check"]!.AsArray())
        {
            var list = c!["readings"]!.AsArray().Select(r => new Reading(r!["t"]!.GetValue<string>(), r["v"]!.GetValue<decimal>(), r["neu"]?.GetValue<bool>() ?? false)).ToList();
            var result = Checks.Check(list, c["v"]!.GetValue<decimal>(), c["t"]!.GetValue<string>(), c["neu"]!.GetValue<bool>(), Now);
            Same(c["result"], result, ValueTol, "check " + c["name"]);
        }
    }

    // ---- Series.cs
    [Fact]
    public void Series_of_readings()
    {
        foreach (var (id, expected) in Root["series"]!.AsObject())
            Same(expected, Dots(Series.Of(Readings[id])), ValueTol, "series " + id);
    }

    [Fact]
    public void Costs()
    {
        foreach (var c in Root["costs"]!.AsArray())
        {
            var points = c!["points"]!.AsArray().Select(p => Point.At(p!["start"]!.GetValue<string>(), 0, p["sum"]!.GetValue<decimal>())).ToList();
            var prices = c["prices"]!.AsArray().Select(p => new PriceEntry(p!["from"]!.GetValue<string>(), p["value"]!.GetValue<decimal>())).ToList();
            var fees = c["fixed"]!.AsArray().Select(p => new PriceEntry(p!["from"]!.GetValue<string>(), p["value"]!.GetValue<decimal>())).ToList();
            Same(c["result"], Series.Costs(points, prices, fees), MoneyTol, "costs");
        }
    }

    [Fact]
    public void Without()
    {
        var c = Root["without"]!;
        var readings = c["readings"]!.AsArray().Select(r => new Reading(r!["t"]!.GetValue<string>(), r["v"]!.GetValue<decimal>())).ToList();
        var used = c["used"]!.AsArray().Select(u => new Row(u!["start"]!.GetValue<long>(), u["change"]!.GetValue<decimal>())).ToList();
        Same(c["result"], Series.Without(readings, used), ValueTol, "without");
    }

    [Fact]
    public void Measured()
    {
        foreach (var c in Root["measured"]!.AsArray())
            Assert.InRange(Series.Measured(Sample.Power(Config), SensorHours, c!["a"]!.GetValue<long>(), c["b"]!.GetValue<long>()), c["result"]!.GetValue<decimal>() - ValueTol, c["result"]!.GetValue<decimal>() + ValueTol);
    }

    [Fact]
    public void Statistics_of_every_meter_with_takeover_for_electricity()
    {
        foreach (var meter in Meters.MeterSet(Config))
        {
            var expected = Root["statistics"]![meter.Id]!;
            var s = Series.Statistics(meter, Readings[meter.Id], SensorHours);
            Assert.Equal(expected["usageId"]!.GetValue<string>(), s.UsageId);
            Assert.Equal(expected["costId"]!.GetValue<string>(), s.CostId);
            Same(expected["usage"], Dots(s.Usage), ValueTol, meter.Id + " usage");
            Same(expected["cost"], Dots(s.Cost), MoneyTol, meter.Id + " cost");
        }
    }

    [Theory, MemberData(nameof(YearData))]
    public void Intervals_and_expected(int year)
    {
        var hours = RowsOf(year).Hours;
        var power = Sample.Power(Config);
        Same(Year(year)["intervals"], Series.Intervals(power, Readings["strom"], hours), ValueTol, "intervals " + year);
        Same(Year(year)["expected"], Series.Expected(power, Readings["strom"], hours, Now), ValueTol, "expected " + year);
    }

    // ---- Rows.cs
    [Theory, MemberData(nameof(YearData))]
    public void Rows_of_the_year(int year)
    {
        var rows = RowsOf(year);
        var expected = Year(year)["rows"]!;
        Same(expected["days"], Dots(rows.Days), ValueTol, "day rows " + year);
        var hours = rows.Hours.ToDictionary(kv => kv.Key, kv => new { count = kv.Value.Count, first = kv.Value[0].Start, last = kv.Value[^1].Start, sum = kv.Value.Sum(r => r.Change) });
        Same(expected["hours"], hours, ValueTol, "hour rows " + year);
        Same(Year(year)["solarRows"], Dots(Rows.SolarDays(Config, Readings, SensorHours)), ValueTol, "solar rows " + year);
    }

    // ---- Year.cs
    [Fact] public void Categories() => Same(Root["categories"], Logic.Year.Categories(Config), ValueTol, "categories");

    [Theory, MemberData(nameof(YearData))]
    public void Year_functions(int year)
    {
        var rows = RowsOf(year).Days;
        var cats = Logic.Year.Categories(Config);
        var y = Year(year);
        foreach (var c in cats)
        {
            Same(y["yearFigures"]![c.Id], Logic.Year.YearFiguresOf(rows, c, year, 2025), ValueTol, $"yearFigures {c.Id} {year}");
            Same(y["yearFiguresNoFull"]![c.Id], Logic.Year.YearFiguresOf(rows, c, year), ValueTol, $"yearFigures (no firstFull) {c.Id} {year}");
            Same(y["yearUse"]![c.Id], Logic.Year.YearUse(rows, c, year, Now), ValueTol, $"yearUse {c.Id} {year}");
            Same(y["monthsUse"]![c.Id], Logic.Year.Months(rows, c.Use, year), ValueTol, $"months use {c.Id} {year}");
            Same(y["monthsCost"]![c.Id], Logic.Year.Months(rows, c.Cost, year), MoneyTol, $"months cost {c.Id} {year}");
        }
        Same(y["yearFiguresSolar"], Logic.Year.YearFiguresOf(rows, cats[0].Solar, [], year), ValueTol, "yearFigures solar " + year);
        Same(y["averages"], Logic.Year.Averages(rows, Config, year, Now), ValueTol, "averages " + year);
        Same(y["latestFor"], Logic.Year.LatestFor(year, Readings), ValueTol, "latestFor " + year);
    }

    // ---- Money.cs
    [Theory, MemberData(nameof(YearData))]
    public void Money_functions(int year)
    {
        var y = Year(year);
        var rows = RowsOf(year).Days;
        Same(y["forecast"], Money.Forecast(Config, Readings, year), MoneyTol, "forecast " + year);
        Same(y["preview"], Money.Preview(Config, Readings, year), MoneyTol, "preview " + year);
        Same(y["payments"], Money.Payments(Config, Readings, y["paymentsToday"]!.GetValue<long>()), MoneyTol, "payments " + year);
        var solar = Rows.SolarDays(Config, Readings, SensorHours);
        var payback = JsonSerializerNode(Money.Payback(solar, Config, Sample.Power(Config), y["paybackNow"]!.GetValue<long>()));
        Same(ToMinutes(y["payback"]?.DeepClone()), ToMinutes(payback), MoneyTol, "payback " + year);
        Assert.NotNull(rows);
    }

    [Fact]
    public void PowerCost()
    {
        foreach (var c in Root["powerCost"]!.AsArray())
            Assert.InRange(Money.PowerCost(Sample.Power(Config), c!["kwh"]!.GetValue<decimal>()), c["result"]!.GetValue<decimal>() - MoneyTol, c["result"]!.GetValue<decimal>() + MoneyTol);
    }

    // ---- ConfigCheck.cs
    [Fact]
    public void Validate()
    {
        foreach (var c in Root["validate"]!.AsArray())
            Same(c!["errors"], ConfigCheck.Validate(c["config"]), ValueTol, "validate " + c["name"]);
    }

    private static JsonNode? JsonSerializerNode(object? o) => System.Text.Json.JsonSerializer.SerializeToNode(o, new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase });
}
