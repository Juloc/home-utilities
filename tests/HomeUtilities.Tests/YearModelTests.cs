using System.Text.Json;
using System.Text.Json.Nodes;
using HomeUtilities.Logic;
using HomeUtilities.Yearly;
using static HomeUtilities.Tests.GoldenFile;

namespace HomeUtilities.Tests;

/// <summary>The model of the year page, fed through the store contract from the golden file, gives the figures of the cards (yearFigures, months, payments).</summary>
public class YearModelTests
{
    public static TheoryData<int> Years => new([2025, 2026]);

    private static async Task<YearView> Build(int year, long? now = null)
    {
        var data = await YearModel.LoadAsync(FakeHomeStore.Golden(), default);
        return YearModel.Build(data!, year, now ?? Now);
    }

    [Theory, MemberData(nameof(Years))]
    public async Task The_tiles_show_the_golden_year_figures(int year)
    {
        var view = await Build(year);
        Assert.Equal(5, view.Tiles.Count);
        foreach (var tile in view.Tiles)
            Same(Root["years"]![year.ToString()]!["yearFigures"]![tile.Category.Id], tile.Figures, ValueTol, $"yearFigures {tile.Category.Id} {year}");
    }

    [Theory, MemberData(nameof(Years))]
    public async Task The_months_are_the_golden_months_in_use(int year)
    {
        var view = await Build(year);
        var golden = Root["years"]![year.ToString()]!;
        foreach (var tile in view.Tiles)
        {
            Same(golden["monthsUse"]![tile.Category.Id], view.Months[tile.Category.Id].Now, ValueTol, "monthsUse " + tile.Category.Id);
            Assert.Equal(12, view.Months[tile.Category.Id].Before.Length);
        }
    }

    [Fact]
    public async Task The_euro_months_are_the_sum_of_the_cost_months()
    {
        var view = await Build(2026);
        var golden = Root["years"]!["2026"]!["monthsCost"]!.AsObject();
        for (var m = 0; m < 12; m++)
            Assert.InRange(Math.Abs(view.Months["euro"].Now[m] - golden.Sum(kv => kv.Value![m]!.GetValue<decimal>())), 0, MoneyTol);
    }

    [Theory]
    [InlineData(2025)]
    [InlineData(2026)]
    [InlineData(2027)]
    public async Task The_payments_are_the_golden_payments(int year)
    {
        // the golden file made the payments of each year at that year's own "today"
        var view = await Build(year, Root["years"]![year.ToString()]!["paymentsToday"]!.GetValue<long>());
        Same(Root["years"]![year.ToString()]!["payments"], view.Payments, MoneyTol, "payments " + year);
    }

    [Fact]
    public async Task The_year_tabs_are_the_years_with_readings_and_the_plan_year()
    {
        var view = await Build(2026);
        Assert.Equal([2025, 2026, 2027], view.Years);
        Assert.True((await Build(2027)).IsPlan);
    }

    [Fact]
    public async Task The_plan_year_has_the_money_going_out_and_no_tiles()
    {
        var view = await Build(2027);
        Assert.Empty(view.Tiles);
        Assert.NotNull(view.Preview);
        Same(Root["years"]!["2027"]!["preview"], view.Preview!.Preview, MoneyTol, "preview 2027");
    }

    [Fact]
    public async Task The_house_statement_is_the_real_bill_for_2025_and_the_estimate_for_2026()
    {
        var real = (await Build(2025)).House!;
        Assert.Equal(321.5m, real.Real!.Result);
        var estimate = (await Build(2026)).House!;
        Same(Root["years"]!["2026"]!["forecast"], estimate.Forecast, MoneyTol, "forecast 2026");
    }

    [Fact]
    public async Task The_solar_payback_is_the_golden_one()
    {
        var view = await Build(2026);
        var actual = JsonNode.Parse(JsonSerializer.Serialize(view.Payback, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        Same(ToMinutes(Root["years"]!["2026"]!["payback"]!.DeepClone()), ToMinutes(actual), MoneyTol, "payback");
    }

    [Fact]
    public async Task Without_settings_there_is_no_data_and_a_config_without_prices_throws()
    {
        Assert.Null(await YearModel.LoadAsync(new FakeHomeStore(null, [], []), default));
        var data = new YearData(JsonNode.Parse("{}"), [], []);
        Assert.Throws<InvalidOperationException>(() => YearModel.Build(data, 2026, Now));
    }
}
