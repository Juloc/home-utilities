using Base.Ui;
using HomeUtilities.Logic;
using HomeUtilities.ReadPages;
using static HomeUtilities.Tests.GoldenFile;

namespace HomeUtilities.Tests;

/// <summary>/ablesen: the overview of the meters and the check before a reading is saved (a block never saves).</summary>
public class ReadModelTests
{
    private static readonly Guid Person = Guid.Parse("00000000-0000-7000-8000-0000000000a9");

    private static ReadInput Input(string meter = "strom", string value = "1960", string date = "2026-12-11", string time = "10:00", bool neu = false, string serial = "", bool confirmed = false) =>
        new(meter, value, date, time, neu, serial, confirmed);

    [Fact]
    public async Task A_reading_that_is_smaller_than_the_one_before_is_blocked_and_not_saved()
    {
        var store = FakeHomeStore.Golden();
        var result = await ReadModel.SaveAsync(store, Input(value: "1900"), Person, Now, default);
        Assert.Equal(ReadOutcome.Blocked, result.Outcome);
        Assert.Equal("value", Assert.Single(result.Fields!).Key);
        Assert.Contains("Kleiner", result.Message);
        Assert.Empty(store.Added);
    }

    [Fact]
    public async Task A_date_in_the_future_is_blocked_and_not_saved()
    {
        var store = FakeHomeStore.Golden();
        var result = await ReadModel.SaveAsync(store, Input(date: "2027-03-01"), Person, Now, default);
        Assert.Equal(ReadOutcome.Blocked, result.Outcome);
        Assert.Empty(store.Added);
    }

    [Fact]
    public async Task A_new_meter_may_start_lower()
    {
        var store = FakeHomeStore.Golden();
        var result = await ReadModel.SaveAsync(store, Input(value: "3", neu: true, serial: "  AB 12 "), Person, Now, default);
        Assert.Equal(ReadOutcome.Saved, result.Outcome);
        var saved = Assert.Single(store.Added);
        Assert.True(saved.NewMeter);
        Assert.Equal("AB 12", saved.Serial);
    }

    [Fact]
    public async Task Too_much_use_warns_and_saves_only_after_the_tick()
    {
        var store = FakeHomeStore.Golden();
        var warned = await ReadModel.SaveAsync(store, Input(value: "7000"), Person, Now, default);
        Assert.Equal(ReadOutcome.Warned, warned.Outcome);
        Assert.Empty(store.Added);
        var saved = await ReadModel.SaveAsync(store, Input(value: "7000", confirmed: true), Person, Now, default);
        Assert.Equal(ReadOutcome.Saved, saved.Outcome);
        Assert.Single(store.Added);
    }

    [Fact]
    public async Task A_good_reading_is_saved_at_the_local_time_typed_and_the_comma_is_read()
    {
        var store = FakeHomeStore.Golden();
        var result = await ReadModel.SaveAsync(store, Input(value: "1 960,5", time: "10:30"), Person, Now, default);
        Assert.Equal(ReadOutcome.Saved, result.Outcome);
        var saved = Assert.Single(store.Added);
        Assert.Equal(1960.5m, saved.Value);
        Assert.Equal(JsTime.Local(2026, 11, 11, 10, 30), saved.TakenAt.ToUnixTimeMilliseconds());
        Assert.NotNull(result.Preview);
    }

    [Theory]
    [InlineData("", "1960", "2026-12-11", "10:00", "meter")]
    [InlineData("strom", "", "2026-12-11", "10:00", "value")]
    [InlineData("strom", "12a", "2026-12-11", "10:00", "value")]
    [InlineData("strom", "1960", "11.12.2026", "10:00", "date")]
    [InlineData("strom", "1960", "2026-12-11", "25:00", "time")]
    public async Task Wrong_fields_are_named_and_nothing_is_saved(string meter, string value, string date, string time, string field)
    {
        var store = FakeHomeStore.Golden();
        var result = await ReadModel.SaveAsync(store, Input(meter, value, date, time), Person, Now, default);
        Assert.Equal(ReadOutcome.Invalid, result.Outcome);
        Assert.True(result.Fields!.ContainsKey(field));
        Assert.Empty(store.Added);
    }

    [Fact]
    public async Task Without_settings_nothing_is_saved()
    {
        var store = new FakeHomeStore(null, [], []);
        Assert.Equal(ReadOutcome.NoSettings, (await ReadModel.SaveAsync(store, Input(), Person, Now, default)).Outcome);
        Assert.Empty(store.Added);
    }

    [Fact]
    public void The_overview_shows_the_last_value_and_the_use_since_the_one_before()
    {
        var rows = ReadModel.Overview(Config, Readings, SensorHours, Now);
        Assert.Equal(["bad_kalt", "bad_warm", "keller", "waerme", "strom"], rows.Select(r => r.Meter.Id));
        var cold = rows[0];
        Assert.Equal(117.3m, cold.Last!.V);
        var list = Readings["bad_kalt"].OrderBy(r => r.Ms).ToList();
        Assert.Equal(Math.Round(list[^1].V - list[^2].V, 4), cold.Plus);
        Assert.Equal((int)Math.Max(1, Math.Round((list[^1].Ms - list[^2].Ms) / 86400000m, MidpointRounding.AwayFromZero)), cold.Days);
        Assert.Null(cold.Today);
    }

    [Fact]
    public void Electricity_shows_what_the_sensors_say_it_reads_today()
    {
        var power = ReadModel.Overview(Config, Readings, SensorHours, Now).Single(r => r.Meter.Id == "strom");
        Assert.NotNull(power.Today);
        Assert.InRange(power.Today!.Value, 1956.044m, 2100m);
        Assert.Equal(Series.Round(1971.2491m), Series.Round(Root["years"]!["2026"]!["expected"]!["value"]!.GetValue<decimal>()));
    }

    [Fact]
    public async Task Only_the_reading_that_was_asked_about_is_deleted()
    {
        var store = FakeHomeStore.Golden();
        var last = await store.LastReadingAsync("bad_kalt");
        Assert.False(await ReadModel.DeleteLastAsync(store, "bad_kalt", "123", Person, default));
        Assert.False(await ReadModel.DeleteLastAsync(store, "nope", "123", Person, default));
        Assert.Empty(store.Deleted);
        Assert.True(await ReadModel.DeleteLastAsync(store, "bad_kalt", last!.TakenAt.ToUnixTimeMilliseconds().ToString(), Person, default));
        Assert.Equal(["bad_kalt"], store.Deleted);
    }
}
