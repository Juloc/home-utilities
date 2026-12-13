using System.Text.Json.Nodes;
using HomeUtilities.Logic;
using static HomeUtilities.Tests.Sample;

namespace HomeUtilities.Tests;

/// <summary>Edge cases of the calc port found by the review of 2026-12-13 (docs/reviews/2026-12-13-FIXES.md), one test per fix.</summary>
public class LogicEdgeTests
{
    private static JsonNode Cfg() => Config.DeepClone();

    // ---- C1, C6, C7: dates
    [Theory]
    [InlineData("0000-01-01")]
    [InlineData("0000-06-15T10:00")]
    public void Year_zero_is_not_a_date_and_does_not_throw(string text) => Assert.False(JsTime.TryParse(text, out _));

    [Fact]
    public void A_price_entry_with_year_zero_gives_the_entries_message()
    {
        var c = Cfg();
        c["prices"]!["strom"]!["unit"] = JsonNode.Parse("""[["0000-01-01", 1]]""");
        Assert.Contains("prices.strom.unit: entries are [date, euro]", ConfigCheck.Validate(c));
    }

    [Fact]
    public void Digits_of_other_scripts_are_not_dates()
    {
        Assert.False(JsTime.TryParse("٢٠٢٤-٠١-٠١", out _));
        var c = Cfg();
        c["solar"] = JsonNode.Parse("""{ "items": [], "since": "٢٠٢٤-٠١-٠١" }""");
        Assert.Contains("solar.since: date YYYY-MM-DD", ConfigCheck.Validate(c));
    }

    [Fact]
    public void A_year_key_with_a_newline_is_not_a_year()
    {
        var c = Cfg();
        c["house"] = JsonNode.Parse("""{ "years": { "2025\n": {}, "2025": {} } }""");
        Assert.Equal(["house.years.2025\n: not a year"], ConfigCheck.Validate(c));
    }

    [Fact]
    public void A_day_that_does_not_exist_stays_refused() => Assert.False(JsTime.TryParse("2026-02-30", out _));

    // ---- C2, C9: payback
    private static JsonObject Bought(string? since = null)
    {
        var c = new JsonObject { ["power"] = new JsonObject { ["solar"] = "sensor.solar" }, ["solar"] = JsonNode.Parse("""{ "items": [["Module", 120], ["Rabatt", -20]] }""") };
        if (since is not null) c["solar"]!["since"] = since;
        return c;
    }

    private static readonly Meter Elec = Power() with { Prices = [new("2024-01-01", 0.2m), new("2026-01-01", 0.4m)] };

    [Fact]
    public void A_since_that_is_no_date_counts_every_row_and_is_not_mixed()
    {
        var days = Rows(("sensor.solar", EveryDay("2025-01-01T00:00:00", "2026-12-31T00:00:00", 0.1m)));
        var now = JsTime.Local(2026, 0, 1, 12);
        var plain = Money.Payback(days, Bought(), Elec, now)!;
        var odd = Money.Payback(days, Bought("2024-05-01T10:00"), Elec, now)!;
        Assert.Equal((plain.Cost, plain.Saved, plain.Left, plain.First, plain.PerYear, plain.Done, plain.Mixed), (odd.Cost, odd.Saved, odd.Left, odd.First, odd.PerYear, odd.Done, odd.Mixed));
        Assert.False(odd.Mixed);
    }

    [Fact]
    public void Payback_after_year_9999_has_no_date_and_never_throws()
    {
        var now = JsTime.Local(2026, 0, 1, 12);
        // 5000 euro to earn, 0.50 a year: 10000 years
        var dear = new JsonObject { ["power"] = new JsonObject { ["solar"] = "sensor.solar" }, ["solar"] = JsonNode.Parse("""{ "items": [["Module", 5000]] }""") };
        var days = Rows(("sensor.solar", EveryDay("2025-01-01T00:00:00", "2026-12-31T00:00:00", 0.1m)));
        var cheap = Elec with { Prices = [new("2024-01-01", 0.0137m)] };   // 36.5 kWh in the last year: 0.50 euro
        var slow = Money.Payback(days, dear, cheap, now)!;
        Assert.Equal(0.5m, slow.PerYear);
        Assert.Null(slow.Done);
        var huge = new JsonObject { ["power"] = new JsonObject { ["solar"] = "sensor.solar" }, ["solar"] = JsonNode.Parse("""{ "items": [["Module", 3000000]] }""") };
        var tiny = Elec with { Prices = [new("2024-01-01", 0.01m)] };
        Money.Payback(days, huge, tiny, now);   // no throw
        // the normal case is unchanged
        Assert.Equal(2032, JsTime.LocalYear(Money.Payback(days, Bought(), Elec, now)!.Done!.Value));
    }

    // ---- C3: keys of house.years that are no year
    [Fact]
    public void A_key_that_is_no_year_changes_nothing_in_the_payments()
    {
        var today = JsTime.Local(2026, 5, 1, 12);
        var before = Money.Payments(Cfg(), [], today);
        var c = Cfg();
        ((JsonObject)c["house"]!["years"]!)["notes"] = new JsonObject { ["result"] = 5 };
        ((JsonObject)c["house"]!["years"]!)["-2024"] = new JsonObject();
        var after = Money.Payments(c, [], today);
        Assert.Equal(before.Items, after.Items);
        Assert.Equal(before.Fee, after.Fee);
    }

    // ---- C4: a JSON null is present, as in JavaScript
    [Fact]
    public void A_null_field_gives_the_message_of_the_JavaScript()
    {
        var c = Cfg();
        c["firstFullYear"] = null;
        c["solar"] = JsonNode.Parse("""{ "items": [], "since": null }""");
        c["house"] = JsonNode.Parse("""{ "years": { "2025": { "fee": null, "paid": null, "result": null, "plan": null, "house": null, "reserve": null, "due": null } } }""");
        var errors = ConfigCheck.Validate(c);
        Assert.Contains("firstFullYear: year as a number", errors);
        Assert.Contains("solar.since: date YYYY-MM-DD", errors);
        Assert.Contains("house.years.2025.due: date YYYY-MM-DD", errors);
        foreach (var k in new[] { "fee", "paid", "result", "plan", "house", "reserve" }) Assert.Contains($"house.years.2025.{k}: number", errors);
    }

    [Fact]
    public void A_result_of_null_without_a_due_date_gives_no_payment()
    {
        var c = Cfg();
        c["house"] = JsonNode.Parse("""{ "years": { "2025": { "result": null } } }""");
        Assert.Empty(Money.Payments(c, [], JsTime.Local(2026, 5, 1, 12)).Items);
    }

    // ---- C5: the import slot of the electricity meter
    [Fact]
    public void Without_an_import_statistic_the_virtual_meter_is_not_taken_from_a_device()
    {
        var c = Cfg();
        c["power"] = JsonNode.Parse("""{ "sensorSince": "2026-01-01", "devices": [{ "use": "w" }] }""");
        var strom = Meters.MeterSet(c).First(m => m.Id == "strom");
        Assert.Equal(["w", ""], strom.Measured!.Add);
        var used = Rows(("w", EveryDay("2026-01-01T12:00:00", "2026-01-30T12:00:00", 10)));
        Assert.Null(Series.Expected(strom, [R("2026-01-01T10:00:00", 100)], used, JsTime.Parse("2026-01-21T10:00:00")));
    }
}
