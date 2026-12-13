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
}
