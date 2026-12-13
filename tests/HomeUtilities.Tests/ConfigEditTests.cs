using System.Text.Json.Nodes;
using HomeUtilities.Logic;

namespace HomeUtilities.Tests;

/// <summary>Plan 2c: the edits of the prices page keep the config valid, keep the order, and never change the doc they get.</summary>
public class ConfigEditTests
{
    private static JsonNode Config() => GoldenFile.Config;

    private static List<string> Dates(JsonNode doc, string meter, string list) => [.. ((JsonArray)doc["prices"]![meter]![list]!).Select(x => (string)x![0]!)];

    [Fact]
    public void The_golden_config_is_valid_to_begin_with() => Assert.Empty(ConfigCheck.Validate(Config()));

    [Fact]
    public void A_price_is_added_last_and_the_config_stays_valid()
    {
        var r = ConfigEdit.AddPrice(Config(), "strom", "unit", "2027-01-01", 0.36m);
        Assert.True(r.Ok);
        Assert.Equal(["2024-01-01", "2026-01-01", "2027-01-01"], Dates(r.Doc!, "strom", "unit"));
        Assert.Equal(0.36m, (decimal)r.Doc!["prices"]!["strom"]!["unit"]![2]![1]!);
        Assert.Empty(ConfigCheck.Validate(r.Doc));
    }

    [Fact]
    public void A_list_without_a_day_price_gets_one()
    {
        var r = ConfigEdit.AddPrice(Config(), "keller", "day", "2026-02-01", 0.1m);
        Assert.True(r.Ok);
        Assert.Equal(["2026-02-01"], Dates(r.Doc!, "keller", "day"));
        Assert.Empty(ConfigCheck.Validate(r.Doc));
    }

    [Theory]
    [InlineData("2025-06-01")]   // before the newest
    [InlineData("2026-01-01")]   // the same day as the newest: dates must rise
    public void A_date_not_after_the_newest_is_refused(string from) => Assert.Equal(ConfigEdit.Codes.DateTooEarly, ConfigEdit.AddPrice(Config(), "strom", "unit", from, 0.4m).Code);

    [Theory]
    [InlineData("", 0.4, ConfigEdit.Codes.Date)]
    [InlineData("01.02.2027", 0.4, ConfigEdit.Codes.Date)]
    [InlineData("2027-02-30", 0.4, ConfigEdit.Codes.Date)]
    [InlineData("2027-01-01", 0, ConfigEdit.Codes.Value)]
    [InlineData("2027-01-01", -1, ConfigEdit.Codes.Value)]
    [InlineData("2027-01-01", 120, ConfigEdit.Codes.Value)]
    public void A_wrong_date_or_value_is_refused(string from, double value, string code) => Assert.Equal(code, ConfigEdit.AddPrice(Config(), "strom", "unit", from, (decimal)value).Code);

    [Fact]
    public void Only_ascii_digits_make_a_date() =>
        Assert.Equal(ConfigEdit.Codes.Date, ConfigEdit.AddPrice(Config(), "strom", "unit", "\u0662\u0660\u0662\u0667-\u0660\u0661-\u0660\u0661", 0.4m).Code);   // Arabic-Indic digits (C6)

    [Fact]
    public void An_unknown_meter_or_list_is_refused()
    {
        Assert.Equal(ConfigEdit.Codes.Meter, ConfigEdit.AddPrice(Config(), "gas", "unit", "2027-01-01", 1m).Code);
        Assert.Equal(ConfigEdit.Codes.List, ConfigEdit.AddPrice(Config(), "strom", "fee", "2027-01-01", 1m).Code);
    }

    [Fact]
    public void The_newest_price_is_removed()
    {
        var r = ConfigEdit.RemoveNewestPrice(Config(), "strom", "day", "2026-01-01");
        Assert.True(r.Ok);
        Assert.Equal(["2024-01-01"], Dates(r.Doc!, "strom", "day"));
        Assert.Empty(ConfigCheck.Validate(r.Doc));
    }

    [Fact]
    public void A_remove_that_names_another_date_than_the_newest_changes_nothing()
    {
        var doc = Config();
        var before = doc.ToJsonString();
        Assert.Equal(ConfigEdit.Codes.PriceChanged, ConfigEdit.RemoveNewestPrice(doc, "strom", "unit", "2024-01-01").Code);
        Assert.Equal(before, doc.ToJsonString());
    }

    [Fact]
    public void Remove_on_an_empty_or_missing_list_is_refused() => Assert.Equal(ConfigEdit.Codes.Empty, ConfigEdit.RemoveNewestPrice(Config(), "keller", "day", "2026-01-01").Code);

    [Fact]
    public void The_only_unit_price_stays() => Assert.Equal(ConfigEdit.Codes.LastPrice, ConfigEdit.RemoveNewestPrice(Config(), "keller", "unit", "2026-01-01").Code);

    [Fact]
    public void The_fee_of_a_known_year_is_set_and_the_rest_of_the_year_stays()
    {
        var r = ConfigEdit.SetFee(Config(), 2025, 301.5m);
        Assert.True(r.Ok);
        Assert.Equal(301.5m, (decimal)r.Doc!["house"]!["years"]!["2025"]!["fee"]!);
        Assert.Equal(1100m, (decimal)r.Doc["house"]!["years"]!["2025"]!["paid"]!);
        Assert.Empty(ConfigCheck.Validate(r.Doc));
    }

    [Fact]
    public void The_fee_of_a_new_year_is_added_last()
    {
        var r = ConfigEdit.SetFee(Config(), 2031, 280m);
        Assert.True(r.Ok);
        Assert.Equal("2031", ((JsonObject)r.Doc!["house"]!["years"]!).Last().Key);
        Assert.Empty(ConfigCheck.Validate(r.Doc));
    }

    [Theory]
    [InlineData(1999, 10)]
    [InlineData(2100, 10)]
    [InlineData(2026, -1)]
    [InlineData(2026, 20000)]
    public void A_wrong_year_or_fee_is_refused(int year, int fee) => Assert.False(ConfigEdit.SetFee(Config(), year, fee).Ok);

    [Fact]
    public void The_input_doc_is_never_changed()
    {
        var doc = Config();
        var before = doc.ToJsonString();
        ConfigEdit.AddPrice(doc, "strom", "unit", "2027-01-01", 0.36m);
        ConfigEdit.RemoveNewestPrice(doc, "strom", "unit", "2026-01-01");
        ConfigEdit.SetFee(doc, 2031, 280m);
        Assert.Equal(before, doc.ToJsonString());
    }

    [Theory]
    [InlineData(0.31845, 5)]
    [InlineData(0.360, 2)]
    [InlineData(5, 0)]
    [InlineData(0.1234567, 7)]
    public void Decimals_counts_without_trailing_zeros(double v, int expected) => Assert.Equal(expected, ConfigEdit.Decimals((decimal)v));
}
