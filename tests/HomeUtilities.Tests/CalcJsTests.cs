using System.Text.Json.Nodes;
using HomeUtilities.Logic;
using static HomeUtilities.Tests.Sample;

namespace HomeUtilities.Tests;

/// <summary>The cases of ha-zaehler's test/calc.test.mjs (made-up values), kept as C# tests. Same numbers, same names of the things they check.</summary>
public class CalcJsTests
{
    private static readonly long Today = JsTime.Local(2026, 11, 11, 12);
    private static readonly Meter Heat = Meter("waerme");

    // ---- parseValue, normSerial
    [Fact]
    public void ParseValue_reads_plain_numbers_only()
    {
        Assert.Equal(123.456m, Checks.ParseValue("00123,456"));
        Assert.Null(Checks.ParseValue("12a"));
        Assert.Null(Checks.ParseValue(""));
        Assert.Null(Checks.ParseValue(null));
        Assert.Equal(1234.5m, Checks.ParseValue("1 234,5"));
    }

    [Fact]
    public void NormSerial_keeps_letters_and_digits_upper_case()
    {
        Assert.Equal("8ZR1234", Checks.NormSerial(" 8 zr-12 34 "));
    }

    // ---- series
    [Fact]
    public void Series_of_nothing_and_of_one_reading()
    {
        Assert.Empty(Series.Of([]));
        var one = Series.Of([R("2026-12-01T09:30:00", 100)]);
        Assert.Equal([(100m, 0m)], one.Select(p => (p.State, p.Sum)));
    }

    [Fact]
    public void Series_has_a_point_per_day_at_noon_and_one_per_reading()
    {
        var s = Series.Of([R("2026-12-11T12:00:00", 110), R("2026-12-01T12:00:00", 100)]);
        Assert.Equal(11, s.Count);
        Assert.Equal([0m, 1m, 10m, 105m], [s[0].Sum, s[1].Sum, s[10].Sum, s[5].State]);
        Assert.All(s, p => Assert.Equal(0, JsTime.LocalFields(p.StartMs).Minute));
    }

    [Fact]
    public void Series_survives_the_summer_time_change()
    {
        var dst = Series.Of([R("2026-03-27T18:00:00", 1), R("2026-04-02T08:00:00", 2)]);
        for (var i = 1; i < dst.Count; i++)
        {
            Assert.True(dst[i].StartMs > dst[i - 1].StartMs);
            Assert.True(dst[i].Sum >= dst[i - 1].Sum);
        }
        Assert.Equal(1m, dst[^1].Sum);
    }

    [Fact]
    public void A_replaced_meter_counts_nothing_for_the_jump()
    {
        var x = Series.Of([R("2026-12-01T12:00:00", 500), R("2026-12-03T12:00:00", 2, true), R("2026-12-05T12:00:00", 4)]);
        Assert.Equal(2m, x[^1].Sum);
    }

    [Fact]
    public void Two_readings_in_the_same_hour_keep_one_point()
    {
        var p = Series.Of([R("2026-12-01T12:05:00", 5), R("2026-12-01T12:40:00", 5.2m)]);
        Assert.Equal([(5.2m, 0.2m)], p.Select(x => (x.State, x.Sum)));
    }

    // ---- check
    private static readonly Reading[] Have = [R("2026-11-01T12:00:00", 100), R("2026-12-01T12:00:00", 104)];

    [Fact]
    public void Check_blocks_and_warns()
    {
        Assert.NotEqual("", Checks.Check(Have, 103, "2026-12-05T12:00:00", false, Today).Block);
        Assert.Equal("", Checks.Check(Have, 1, "2026-12-05T12:00:00", true, Today).Block);
        Assert.Equal("", Checks.Check(Have, 105, "2026-12-05T12:00:00", false, Today).Warn);
        Assert.NotEqual("", Checks.Check(Have, 140, "2026-12-05T12:00:00", false, Today).Warn);
        Assert.NotEqual("", Checks.Check(Have, 105, "2026-11-15T12:00:00", false, Today).Block);
        Assert.NotEqual("", Checks.Check(Have, 105, "2099-01-01T12:00:00", false, Today).Block);
    }

    // ---- costs
    [Fact]
    public void Fixed_fees_run_per_day_from_their_start()
    {
        var fee = Series.Costs([Point.At("2026-01-01T00:00:00Z", 0, 0), Point.At("2026-01-03T00:00:00Z", 0, 0), Point.At("2026-01-05T00:00:00Z", 0, 0)],
            [new("2025-01-01", 1)], [new("2026-01-02T00:00:00Z", 3), new("2026-01-04T00:00:00Z", 5)]);
        Assert.Equal([0m, 3m, 13m], fee.Select(p => p.Sum));
    }

    [Fact]
    public void Price_changes_count_from_their_date_on()
    {
        var k = Series.Costs([Point.At("2026-01-01T00:00:00Z", 0, 0), Point.At("2026-01-02T00:00:00Z", 0, 10), Point.At("2026-01-04T00:00:00Z", 0, 30)],
            [new("2025-01-01", 1), new("2026-01-03T00:00:00Z", 2)]);
        Assert.Equal([0m, 10m, 50m], k.Select(p => p.Sum));
    }

    // ---- meterSet, statistics
    [Fact]
    public void Statistics_of_the_heating_meter_have_the_ids_and_the_cost()
    {
        var hs = Series.Statistics(Heat, [R("2026-12-01T12:00:00", 0), R("2026-12-03T12:00:00", 100)]);
        Assert.Equal("zaehler:waerme", hs.UsageId);
        Assert.Equal("zaehler:waerme_kosten", hs.CostId);
        Assert.Equal(100 * 0.2m + 2 * 1m, hs.Cost[^1].Sum, 4);
        Assert.Equal("wasser:bad_kalt_kosten", Series.Statistics(Meter("bad_kalt"), [R("2026-12-01T12:00:00", 1)]).CostId);
    }

    [Fact]
    public void MeterSet_needs_prices_and_gives_electricity_its_sensors()
    {
        Assert.Throws<InvalidOperationException>(() => Meters.MeterSet(JsonNode.Parse("""{ "prices": {} }""")));
        Assert.Equal("sensor.washer", Power().Minus![0]);
        Assert.Equal(["sensor.washer", "sensor.import"], Power().Measured!.Add);
        Assert.Equal(["sensor.export"], Power().Measured!.Less);
        Assert.Empty(Meters.All[0].Prices);
    }

    // ---- without, takeover, intervals
    private static readonly Meter Taking = Power() with { Until = "2026-01-06T13:00:00", Minus = ["w"], Measured = new(["w", "s"], ["back"]) };

    private static RowSet Daily(decimal v) => Rows(("w", Daily1(v)), ("s", Daily1(v * 8)), ("back", Daily1(v)));

    private static Row[] Daily1(decimal v) => [.. Enumerable.Range(0, 10).Select(i => new Row(JsTime.Local(2026, 0, 1 + i, 13), v))];

    [Fact]
    public void What_other_sources_count_is_taken_out_once()
    {
        List<Row> flat = [new(JsTime.Parse("2025-12-31T10:00:00"), 50), new(JsTime.Parse("2026-01-02T10:00:00"), 30)];
        var result = Series.Without([R("2026-01-01T12:00:00", 100), R("2026-01-11T12:00:00", 200)], flat);
        Assert.Equal([100m, 170m], result.Select(r => r.V));
    }

    private static readonly Reading[] Two = [R("2026-01-01T12:00:00", 100), R("2026-01-11T12:00:00", 200)];

    [Fact]
    public void Takeover_before_the_edge_the_meter_after_it_only_what_no_sensor_saw()
    {
        var used = Daily(1);
        var i = Assert.Single(Series.Intervals(Taking, Two, used));
        Assert.Equal((Two[0].T, Two[1].T, 100m, 80m, 20m), (i.From, i.To, i.Meter, i.Seen, i.Rest));
        var t2 = Series.Takeover(Taking, Two, used);
        Assert.Equal(45m, t2.Single(y => y.StartMs == JsTime.Parse("2026-01-06T12:00:00")).Sum);
        Assert.Equal(55m, t2[^1].Sum);
        Assert.Equal(100m, t2[^1].Sum + 10 + 35);
    }

    [Fact]
    public void Sensors_that_saw_more_than_the_meter_are_taken_back_the_total_ends_at_the_meter()
    {
        var used = Rows(("w", Daily1(1)), ("s", Daily1(20)), ("back", Daily1(0)));
        Assert.Equal(-10m, Math.Round(Series.Takeover(Taking, Two, used)[^1].Sum));
    }

    [Fact]
    public void The_virtual_meter_is_the_last_photo_plus_what_the_sensors_saw_corrected_by_the_gap()
    {
        var virtualMeter = Power() with { Measured = new(["s"], []) };
        var ten = Rows(("s", EveryDay("2026-01-01T12:00:00", "2026-01-30T12:00:00", 10)));
        Reading[] photos = [R("2026-01-01T10:00:00", 100), R("2026-01-11T10:00:00", 205)];   // meter 105, sensors 100
        var guess = Series.Expected(virtualMeter, photos, ten, JsTime.Parse("2026-01-21T10:00:00"))!;
        Assert.Equal((1.05m, 105m, 310m), (guess.Factor, guess.Use, guess.Value));
        Assert.Null(Series.Expected(virtualMeter, photos, [], JsTime.Parse("2026-01-21T10:00:00")));
        Assert.Null(Series.Expected(Heat, photos, ten, Today));
    }

    // ---- year figures
    private static Category Cat(string id, JsonNode? config = null) => Year.Categories(config ?? Config).First(c => c.Id == id);

    private static Row D(int y, int mo, int d, decimal change) => Day(y, mo, d, change);

    private static readonly Category Warmth = Cat("waerme");

    [Fact]
    public void Year_figures_compare_the_same_days_of_both_years()
    {
        var rows = Rows(("zaehler:waerme", [D(2025, 0, 1, 5), D(2025, 1, 10, 7), D(2025, 11, 31, 100), D(2026, 0, 2, 4), D(2026, 1, 10, 2)]));
        var f = Year.YearFiguresOf(rows, Warmth, 2026);
        Assert.Equal((6m, 6m, 12m), (f.Use, f.Cmp!.Now, f.Cmp.Before));
        Assert.Equal((0, 1), (JsTime.LocalFields(f.Cmp.From).Month0, JsTime.LocalFields(f.Cmp.To).Month0));
        var full = Year.YearFiguresOf(rows, Warmth, 2025);
        Assert.Equal(112m, full.Use);
        Assert.Null(full.Cmp);
        Assert.Null(Year.YearFiguresOf(rows, Warmth, 2026, 2026).Cmp);   // the year before was not a full one
        Assert.True(Year.YearFiguresOf(rows, Cat("keller"), 2026).None);
    }

    [Fact]
    public void A_year_that_starts_late_is_compared_from_there_on()
    {
        var late = Rows(("zaehler:waerme", [D(2025, 4, 1, 1), D(2025, 11, 31, 9), D(2026, 0, 1, 50), D(2026, 4, 1, 2), D(2026, 11, 31, 3)]));
        var g = Year.YearFiguresOf(late, Warmth, 2026);
        Assert.Equal((4, 5m, 10m), (JsTime.LocalFields(g.Cmp!.From).Month0, g.Cmp.Now, g.Cmp.Before));
    }

    [Fact]
    public void Months_add_up_per_month()
    {
        Assert.Equal(9m, Year.Months(Rows(("zaehler:waerme_kosten", [D(2026, 2, 3, 9)])), Warmth.Cost, 2026)[2]);
    }

    [Fact]
    public void Electricity_counts_the_meter_rest_the_sensors_and_takes_the_feed_in_off()
    {
        var e = Year.YearFiguresOf(Rows(("zaehler:strom", [D(2026, 0, 1, 10)]), ("sensor.import", [D(2026, 0, 2, 8)]), ("sensor.export", [D(2026, 0, 2, 1)]), ("sensor.washer", [D(2026, 0, 2, 2)])), Cat("strom"), 2026);
        Assert.Equal(19m, e.Use);
    }

    [Fact]
    public void Solar_is_not_in_what_is_paid_but_part_of_what_the_household_uses()
    {
        var sun = Config;
        sun["average"] = JsonNode.Parse("""{ "items": [{ "name": "Strom", "meters": ["strom"], "perYear": 1900 }] }""");
        var rows = Rows(("zaehler:strom", EveryDay("2025-01-01T00:00:00", "2026-12-08T00:00:00", 5)), ("sensor.solar", EveryDay("2025-01-01T00:00:00", "2026-12-08T00:00:00", 1)));
        Assert.Equal(365 * 5m, Year.YearFiguresOf(rows, Cat("strom", sun), 2025).Use);
        Assert.Equal(365 * 6m, Year.Averages(rows, sun, 2025, JsTime.Local(2026, 11, 8))[0].You);
        var none = Config;
        none["power"] = new JsonObject();
        Assert.Empty(Year.Categories(none).First(c => c.Id == "strom").Solar);
    }

    // ---- house statement
    private static Dictionary<string, List<Reading>> Meters3 => new()
    {
        ["waerme"] = [R("2026-12-08T09:00:00", 3000)], ["bad_warm"] = [R("2026-12-08T09:00:00", 40)], ["bad_kalt"] = [R("2026-12-08T09:00:00", 90)],
    };

    [Fact]
    public void House_statement_lines_result_and_too_early()
    {
        var fc = Money.Forecast(Config, Meters3, 2026)!;
        // heat (3000-2000)*0.2+100, warm 10*9+10, water (10+2 guessed+10)*5+20, house 800, reserve 400
        Assert.Equal([300m, 100m, 130m, 800m, 400m], fc.Lines.Select(l => l.Eur));
        Assert.Equal((1730m, 1200m, 530m, false, false), (fc.Total, fc.Paid, fc.Result, fc.Missing, fc.Early));
        Assert.True(Money.Forecast(Config, new() { ["waerme"] = [R("2026-03-01T09:00:00", 2200)] }, 2026)!.Early);
        Assert.Null(Money.Forecast(Config, [], 2027));
    }

    [Fact]
    public void LatestFor_counts_a_photo_in_early_January_as_the_end_of_the_year()
    {
        var latest = Year.LatestFor(2026, new() { ["a"] = [R("2027-02-06T10:00:00", 3), R("2027-01-02T10:00:00", 2), R("2026-12-08T10:00:00", 1)] });
        Assert.Equal(2m, latest["a"]!.V);
    }

    [Fact]
    public void Payments_a_bill_until_its_due_date_then_the_estimate_and_the_fee_change()
    {
        var p = Money.Payments(Config, Meters3, JsTime.Local(2026, 11, 8));
        Assert.Equal([(2025, 321.5m, false), (2026, 530m, true)], p.Items.Select(i => (i.Year, i.Amount!.Value, i.Estimate)));
        Assert.Equal((2026, 100m, 150m), (p.Fee.Year, p.Fee.Now, p.Fee.Next));
        Assert.Equal([2026], Money.Payments(Config, Meters3, JsTime.Local(2027, 1, 1)).Items.Select(i => i.Year));
    }

    // ---- validate
    [Fact]
    public void Validate_tells_what_is_wrong()
    {
        Assert.Empty(ConfigCheck.Validate(Config));
        var cheap = Config;
        cheap["prices"]!["waerme"] = JsonNode.Parse("""{ "unit": [["2026-01-01", 18.3]] }""");
        Assert.Empty(ConfigCheck.Validate(cheap));
        var cents = Config;
        cents["prices"]!["waerme"] = JsonNode.Parse("""{ "unit": [["2026-01-01", 183]] }""");
        Assert.Contains("cents", ConfigCheck.Validate(cents)[0]);
        var text = Config;
        text["house"] = JsonNode.Parse("""{ "years": { "2026": { "fee": "182" } } }""");
        Assert.Contains("fee", ConfigCheck.Validate(text)[0]);
        Assert.True(ConfigCheck.Validate(new JsonObject()).Count >= 5);
        var average = Config;
        average["average"] = JsonNode.Parse("""{ "items": [{ "name": "x", "meters": ["gas"], "perYear": 1 }] }""");
        Assert.Contains("average", ConfigCheck.Validate(average)[0]);
        var solar = Config;
        solar["solar"] = JsonNode.Parse("""{ "items": [["x", "1"]] }""");
        Assert.Contains("solar", ConfigCheck.Validate(solar)[0]);
    }

    // ---- typical household
    private static readonly long Dec8 = JsTime.Local(2026, 11, 8);

    [Fact]
    public void A_typical_household_a_whole_year_or_the_last_12_months_of_the_running_one()
    {
        var heatRows = Rows(("zaehler:waerme", EveryDay("2025-01-01T00:00:00", "2026-12-08T00:00:00", 10)));
        Assert.Equal(3650m, Year.YearUse(heatRows, Warmth, 2025, Dec8));                // a finished year
        Assert.Null(Year.YearUse(Rows(("zaehler:waerme", EveryDay("2026-05-01T00:00:00", "2026-12-08T00:00:00", 10))), Warmth, 2026, Dec8));
        Assert.Equal(3650m, Year.YearUse(heatRows, Warmth, 2026, Dec8));                // the last 365 days
        var avg = Config;
        avg["average"] = JsonNode.Parse("""{ "items": [{ "name": "Heizung", "meters": ["waerme"], "perYear": 3000 }] }""");
        var a = Assert.Single(Year.Averages(heatRows, avg, 2026, Dec8));
        Assert.Equal((3650m, 3000m, "kWh"), (a.You, a.PerYear, a.Unit));
        Assert.Empty(Year.Averages([], avg, 2026, Today));
    }

    [Fact]
    public void A_cellar_meter_without_a_photo_this_year_counts_with_its_year_before_and_says_so()
    {
        var water = Rows(("wasser:bad_kalt", EveryDay("2025-01-01T00:00:00", "2026-12-08T00:00:00", 0.2m)), ("wasser:keller", EveryDay("2025-01-01T00:00:00", "2025-12-31T00:00:00", 0.02m)));
        var both = Config;
        both["firstFullYear"] = 2025;
        both["average"] = JsonNode.Parse("""{ "items": [{ "name": "Wasser", "meters": ["bad_kalt", "keller"], "perYear": 90 }] }""");
        var w = Assert.Single(Year.Averages(water, both, 2026, Dec8));
        Assert.Equal(80.3m, Math.Round(w.You * 10) / 10);
        Assert.Equal(["Waschküche"], w.Old);
    }

    // ---- preview, powerCost
    [Fact]
    public void Preview_of_a_year_that_has_not_started()
    {
        var next = Config;
        next["house"]!["years"]!["2027"] = JsonNode.Parse("""{ "fee": 150, "plan": 1800, "house": 900, "reserve": 400 }""");
        var pv = Money.Preview(next, Meters3, 2027)!;
        Assert.Equal((1800m, 1800m, 530m, 1830m, 30m), (pv.Paid, pv.Plan!.Value, pv.Own!.Energy, pv.Own.Total, pv.Own.Result));
        Assert.Null(Money.Preview(next, [], 2027)!.Own);
        Assert.Null(Money.Preview(next, Meters3, 2030));
    }

    [Fact]
    public void PowerCost_is_a_year_at_the_newest_price_and_fee()
    {
        Assert.Equal(1000 * 0.3m + 365 * 0.5m, Money.PowerCost(Power(), 1000));
    }

    // ---- solar payback
    [Fact]
    public void Payback_uses_the_price_of_the_day_and_forecasts_only_with_a_whole_year_of_data()
    {
        var bought = new JsonObject { ["power"] = new JsonObject { ["solar"] = "sensor.solar" }, ["solar"] = JsonNode.Parse("""{ "items": [["Module", 120], ["Rabatt", -20]] }""") };
        var meter = Power() with { Prices = [new("2024-01-01", 0.2m), new("2026-01-01", 0.4m)] };
        var days = Rows(("sensor.solar", EveryDay("2025-01-01T00:00:00", "2026-12-31T00:00:00", 0.1m)));
        var paid = Money.Payback(days, bought, meter, JsTime.Local(2026, 0, 1, 12))!;
        Assert.Equal((100m, 7.32m, 92.68m, 14.6m), (paid.Cost, paid.Saved, paid.Left, paid.PerYear!.Value));
        Assert.Equal(2032, JsTime.LocalYear(paid.Done!.Value));
        Assert.Null(Money.Payback(days, bought, meter, JsTime.Local(2025, 5, 1))!.Done);   // not a whole year yet
        var since = (JsonObject)bought.DeepClone();
        since["solar"]!["since"] = "2026-01-01";
        Assert.Single(Money.Payback(days, since, meter, JsTime.Local(2026, 0, 2))!.Years);
        // savings count from "since" (local midnight), the forecast still knows the whole last year
        var older = (JsonObject)bought.DeepClone();
        older["solar"]!["since"] = "2025-07-01";
        var newer = Money.Payback(days, older, meter, JsTime.Local(2026, 0, 1, 12))!;
        Assert.Equal((3.7m, 14.6m, true), (newer.Saved, newer.PerYear!.Value, newer.Mixed));
        Assert.Equal(1, JsTime.LocalFields(newer.First!.Value).Day);
        Assert.Null(Money.Payback(days, new JsonObject { ["power"] = new JsonObject() }, meter, Today));
    }
}
