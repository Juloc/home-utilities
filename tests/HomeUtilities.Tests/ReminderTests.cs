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

    private static DataSources Db(AppKit kit) => kit.App.Services.GetRequiredService<DataSources>();

    [Fact]
    public async Task Blocked_invited_and_unconfirmed_people_get_none()
    {
        await using var kit = await AppKit.StartAsync(background: false);
        var (a, _) = await kit.AddPersonAsync("Anna Example", "member");
        var (blocked, _) = await kit.AddPersonAsync("Bo Example", "member");
        var (invited, _) = await kit.AddPersonAsync("Ida Example", "member");
        var (unconfirmed, _) = await kit.AddPersonAsync("Uwe Example", "member");
        await Db(kit).Write.ExecAsync("update users set state = 'blocked' where id = $1", default, blocked);
        await Db(kit).Write.ExecAsync("update users set state = 'invited' where id = $1", default, invited);
        await Db(kit).Write.ExecAsync("update users set totp_confirmed = false where id = $1", default, unconfirmed);
        Assert.Equal(1, await kit.App.Services.GetRequiredService<ReminderWorker>().RunOnceAsync(SecondSaturday, default));
        Assert.Equal(1, await CountAsync(kit, a));
        Assert.Equal(0, await CountAsync(kit, blocked));
        Assert.Equal(0, await CountAsync(kit, invited));
        Assert.Equal(0, await CountAsync(kit, unconfirmed));
    }

    [Fact]
    public async Task A_send_that_fails_is_retried_alone_in_the_next_round_and_nobody_is_told_twice()
    {
        await using var kit = await AppKit.StartAsync(background: false);
        var (a, _) = await kit.AddPersonAsync("Anna Example", "member");
        var (b, _) = await kit.AddPersonAsync("Ben Example", "member");
        var (c, _) = await kit.AddPersonAsync("Cem Example", "member");
        // the store of the notification refuses one person in round 1 (a real failure of the send, no stand-in for the notifier)
        await Db(kit).Write.ExecAsync(
            "create function refuse_b() returns trigger as $$ begin if new.user_id = '" + b + "'::uuid then raise exception 'refused'; end if; return new; end $$ language plpgsql", default);
        await Db(kit).Write.ExecAsync("create trigger refuse_b before insert on notifications for each row execute function refuse_b()", default);
        var worker = kit.App.Services.GetRequiredService<ReminderWorker>();
        Assert.Equal(2, await worker.RunOnceAsync(SecondSaturday, default));
        Assert.Equal(0, await CountAsync(kit, b));
        await Db(kit).Write.ExecAsync("drop trigger refuse_b on notifications", default);
        Assert.Equal(1, await worker.RunOnceAsync(SecondSaturday.AddMinutes(15), default));
        Assert.Equal(0, await worker.RunOnceAsync(SecondSaturday.AddMinutes(30), default));
        Assert.Equal(1, await CountAsync(kit, a));
        Assert.Equal(1, await CountAsync(kit, b));
        Assert.Equal(1, await CountAsync(kit, c));
    }
}
