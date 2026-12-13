using Base.Accounts;
using Base.Data;
using Base.Web.Settings;
using HomeUtilities.Service;
using HomeUtilities.Workers;
using Microsoft.Extensions.DependencyInjection;

namespace HomeUtilities.Tests;

/// <summary>The monthly reminder on a real database: once a month, only for people who may take readings and did not switch it off.</summary>
public class ReminderTests
{
    private static readonly DateTimeOffset SecondSaturday = new(2026, 12, 12, 11, 0, 0, TimeSpan.Zero);   // 12:00 Berlin

    private static async Task<long> CountAsync(AppKit kit, Guid person) =>
        await kit.App.Services.GetRequiredService<DataSources>().Write.ScalarAsync<long>("select count(*) from notifications where user_id = $1 and kind = 'readings.monthly'", default, person);

    [Fact]
    public async Task Sends_once_a_month_and_a_second_round_sends_nothing()
    {
        await using var kit = await AppKit.StartAsync(background: false);
        var (a, _) = await kit.AddPersonAsync("Anna Example", "member");
        var worker = kit.App.Services.GetRequiredService<ReminderWorker>();
        Assert.Equal(1, await worker.RunOnceAsync(SecondSaturday, default));
        Assert.Equal(0, await worker.RunOnceAsync(SecondSaturday.AddHours(2), default));
        Assert.Equal(1, await CountAsync(kit, a));
        // the next month sends again
        Assert.Equal(1, await worker.RunOnceAsync(new DateTimeOffset(2027, 1, 9, 11, 0, 0, TimeSpan.Zero), default));
        Assert.Equal(1, await CountAsync(kit, a));   // the notification has a key: the later one replaces the earlier
    }

    [Fact]
    public async Task Nothing_is_sent_outside_the_window()
    {
        await using var kit = await AppKit.StartAsync(background: false);
        var (a, _) = await kit.AddPersonAsync("Anna Example", "member");
        var worker = kit.App.Services.GetRequiredService<ReminderWorker>();
        Assert.Equal(0, await worker.RunOnceAsync(SecondSaturday.AddDays(7), default));
        Assert.Equal(0, await worker.RunOnceAsync(SecondSaturday.AddHours(-2), default));
        Assert.Equal(0, await CountAsync(kit, a));
    }

    [Fact]
    public async Task A_person_who_switched_it_off_gets_none()
    {
        await using var kit = await AppKit.StartAsync(background: false);
        var (a, _) = await kit.AddPersonAsync("Anna Example", "member");
        var (b, _) = await kit.AddPersonAsync("Ben Example", "member");
        await kit.App.Services.GetRequiredService<SettingsStore>().SetAsync(b, ReminderSender.SettingKey, "false");
        Assert.Equal(1, await kit.App.Services.GetRequiredService<ReminderWorker>().RunOnceAsync(SecondSaturday, default));
        Assert.Equal(1, await CountAsync(kit, a));
        Assert.Equal(0, await CountAsync(kit, b));
    }

    [Fact]
    public async Task A_member_without_readings_write_gets_none()
    {
        await using var kit = await AppKit.StartAsync(background: false);
        var (a, _) = await kit.AddPersonAsync("Anna Example", "member");
        var (g, _) = await kit.AddPersonAsync("Gast Example", "guest");   // a role the app does not know: no permission at all
        await kit.App.Services.GetRequiredService<ReminderWorker>().RunOnceAsync(SecondSaturday, default);
        Assert.Equal(1, await CountAsync(kit, a));
        Assert.Equal(0, await CountAsync(kit, g));
    }
}
