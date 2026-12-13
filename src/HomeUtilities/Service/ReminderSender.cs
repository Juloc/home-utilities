using Base.Accounts;
using Base.Data;
using Base.Service;
using Base.Web.Notifications;
using HomeUtilities.Logic;
using Microsoft.Extensions.Logging;

namespace HomeUtilities.Service;

/// <summary>
/// The monthly reminder to read the meters (docs/PLAN-v0.1.md, 2e): claims (month, person) in <c>reminder_sent</c> first and tells the person only when that insert took it, so a second round, a restart or a second server sends nothing twice.
/// A worker calls it, not a request, so it is a plain class and not a door (no caller, no permission of its own); it reads people and their switch, never a person's data. Recipients: active people whose role gives
/// <c>readings.write</c> and who did not switch <see cref="SettingKey"/> off.
/// </summary>
public sealed class ReminderSender(DataSources data, Permissions permissions, Notifier notifier, ILogger<ReminderSender> log)
{
    /// <summary>The person's switch (a bool setting, on until the person switches it off).</summary>
    public const string SettingKey = "reminder.monthly";

    public const string Permission = "readings.write";

    public static NotificationDraft Draft { get; } = new("readings.monthly", "Zähler ablesen",
        "Waschküche, Strom, Bad kalt, Bad warm und Heizung (kWh-Anzeige) fotografieren.", "/ablesen", "info") { Key = "readings.monthly" };

    /// <summary>
    /// Tells every recipient of the month of <paramref name="now"/> who was not told yet; how many people were told. Per person: the claim (month, person) is inserted first and the person is told only when that insert took it;
    /// a failed send is logged and its claim removed, so the next round retries only that person (the draft's Key replaces a repeat, it never piles up).
    /// </summary>
    public async Task<int> SendMonthAsync(DateTimeOffset now, CancellationToken ct)
    {
        var month = ReminderRule.Month(now);
        var rows = await data.Write.QueryAsync(
            "select u.id, u.roles from users u where u.state = 'active' and (u.totp_confirmed or u.hub_sub is not null) "
            + "and not exists (select 1 from user_settings s where s.user_id = u.id and s.key = $1 and s.value = 'false'::jsonb) "
            + "and not exists (select 1 from reminder_sent r where r.month = $2 and r.user_id = u.id)",
            r => (Id: r.GetGuid(0), Roles: r.GetFieldValue<string[]>(1)), ct, SettingKey, month);
        var told = 0;
        foreach (var id in rows.Where(p => p.Roles.Any(role => permissions.Has(role, Permission))).Select(p => p.Id))
        {
            var took = await data.Write.ExecAsync("insert into reminder_sent (month, user_id, sent_at) values ($1, $2, $3) on conflict do nothing", ct, month, id, now);
            if (took == 0) continue;
            try
            {
                await notifier.SendAsync(id, Draft, ct);   // after the commit (SHELL-05)
                told++;
            }
            catch (Exception e)
            {
                await data.Write.ExecAsync("delete from reminder_sent where month = $1 and user_id = $2", default, month, id);   // not kept: the next round retries this person
                if (e is OperationCanceledException && ct.IsCancellationRequested) throw;
                log.LogWarning(e, "The monthly reminder to one person failed; the next round tries again.");
            }
        }
        return told;
    }
}
