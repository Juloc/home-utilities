using Base.Accounts;
using Base.Data;
using Base.Service;
using Base.Web.Notifications;
using HomeUtilities.Logic;

namespace HomeUtilities.Service;

/// <summary>
/// The monthly reminder to read the meters (docs/PLAN-v0.1.md, 2e): takes the month in <c>reminder_sent</c> first and tells the people only when that insert took it, so a second round, a restart or a second server sends nothing.
/// A worker calls it, not a request, so it is a plain class and not a door (no caller, no permission of its own); it reads people and their switch, never a person's data. Recipients: active people whose role gives
/// <c>readings.write</c> and who did not switch <see cref="SettingKey"/> off.
/// </summary>
public sealed class ReminderSender(DataSources data, Permissions permissions, Notifier notifier)
{
    /// <summary>The person's switch (a bool setting, on until the person switches it off).</summary>
    public const string SettingKey = "reminder.monthly";

    public const string Permission = "readings.write";

    public static NotificationDraft Draft { get; } = new("readings.monthly", "Zähler ablesen",
        "Waschküche, Strom, Bad kalt, Bad warm und Heizung (kWh-Anzeige) fotografieren.", "/ablesen", "info") { Key = "readings.monthly" };

    /// <summary>Sends the reminder of the month of <paramref name="now"/> if no round did yet; how many people were told.</summary>
    public async Task<int> SendMonthAsync(DateTimeOffset now, CancellationToken ct)
    {
        List<Guid> people;
        await using (var tx = await SqlTx.BeginAsync(data.Write, ct))
        {
            var took = await tx.ExecAsync("insert into reminder_sent (month, sent_at) values ($1, $2) on conflict (month) do nothing", ct, ReminderRule.Month(now), now);
            if (took == 0) return 0;
            var rows = await tx.QueryAsync(
                "select u.id, u.roles from users u where u.state = 'active' and (u.totp_confirmed or u.hub_sub is not null) "
                + "and not exists (select 1 from user_settings s where s.user_id = u.id and s.key = $1 and s.value = 'false'::jsonb)",
                r => (Id: r.GetGuid(0), Roles: r.GetFieldValue<string[]>(1)), ct, SettingKey);
            people = rows.Where(p => p.Roles.Any(role => permissions.Has(role, Permission))).Select(p => p.Id).ToList();
            await tx.CommitAsync(ct);
        }
        foreach (var id in people) await notifier.SendAsync(id, Draft, ct);   // after the commit (SHELL-05)
        return people.Count;
    }
}
