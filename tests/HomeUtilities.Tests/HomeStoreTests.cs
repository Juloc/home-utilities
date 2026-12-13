using HomeUtilities.Service;
using Microsoft.Extensions.DependencyInjection;

namespace HomeUtilities.Tests;

/// <summary>The store behind <see cref="IHomeStore"/> on a real database (TEST-01): what protects a reading.</summary>
public class HomeStoreTests
{
    private static readonly Guid By = Guid.Parse("00000000-0000-7000-8000-0000000000b1");
    private static readonly DateTimeOffset At = new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AddReading_refuses_a_second_reading_at_the_same_meter_and_time()
    {
        await using var kit = await AppKit.StartAsync();
        var store = kit.App.Services.GetRequiredService<IHomeStore>();

        Assert.True(await store.AddReadingAsync(new NewReading("strom", At, 100m, false, null), By));
        Assert.False(await store.AddReadingAsync(new NewReading("strom", At, 105m, false, null), By));
        // another meter at the same time, and the same meter at another time, are fine
        Assert.True(await store.AddReadingAsync(new NewReading("keller", At, 5m, false, null), By));
        Assert.True(await store.AddReadingAsync(new NewReading("strom", At.AddDays(1), 110m, false, "A-1"), By));

        var readings = await store.ReadingsAsync();
        Assert.Equal([100m, 110m], readings["strom"].Select(r => r.V));
        var last = await store.LastReadingAsync("strom");
        Assert.Equal(110m, last!.Value);
        Assert.Equal("hand", last.Source);
        Assert.Equal("A-1", last.Serial);
    }

    [Fact]
    public async Task Deleting_the_last_reading_removes_only_it_and_remembers_it()
    {
        await using var kit = await AppKit.StartAsync();
        var store = kit.App.Services.GetRequiredService<IHomeStore>();
        Assert.False(await store.DeleteLastReadingAsync("strom", By));
        await store.AddReadingAsync(new NewReading("strom", At, 100m, false, null), By);
        await store.AddReadingAsync(new NewReading("strom", At.AddDays(1), 110m, false, null), By);

        Assert.True(await store.DeleteLastReadingAsync("strom", By));
        Assert.Equal([100m], (await store.ReadingsAsync())["strom"].Select(r => r.V));
        Assert.Equal(1, await Count(kit, "select count(*) from reading_deleted where meter_id = 'strom' and taken_at = $1", At.AddDays(1)));
    }

    [Fact]
    public async Task The_settings_are_null_before_the_first_save_and_every_save_keeps_the_old_doc()
    {
        await using var kit = await AppKit.StartAsync();
        var store = kit.App.Services.GetRequiredService<IHomeStore>();
        Assert.Null(await store.ConfigAsync());

        await store.SaveConfigAsync(System.Text.Json.Nodes.JsonNode.Parse("""{"a":1}""")!, By);
        await store.SaveConfigAsync(System.Text.Json.Nodes.JsonNode.Parse("""{"a":1}""")!, By);   // the same doc again: nothing new in the history
        await store.SaveConfigAsync(System.Text.Json.Nodes.JsonNode.Parse("""{"a":2}""")!, By);
        Assert.Equal(2, (await store.ConfigAsync())!["a"]!.GetValue<int>());
        Assert.Equal(1, await Count(kit, "select count(*) from home_config_history"));
    }

    internal static async Task<long> Count(AppKit kit, string sql, params object?[] args)
    {
        var data = kit.App.Services.GetRequiredService<Npgsql.NpgsqlDataSource>();
        return (await Base.Data.Db.QueryAsync(data, sql, r => r.GetInt64(0), default, args))[0];
    }
}
