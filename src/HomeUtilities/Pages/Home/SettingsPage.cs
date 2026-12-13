using Base.Core;
using Base.Service;
using Base.Ui;
using Base.Web;
using Base.Web.Pages;
using Base.Web.Settings;
using HomeUtilities.Service;

namespace HomeUtilities.Home;

/// <summary>The settings: the base's areas (look, account, devices, installation) and the person's own switch for the AI. The app has no settings of its own yet.</summary>
[Page("/settings", Permissions.Session, MaxBody = 4096)]
public sealed class SettingsPage(ReadAiState readAi, ReadPersonSettings readSettings, SaveSettings save) : Page
{
    private bool _reminder = true;
    private AiState _ai = new(false, false, 0, 0);

    public override async ValueTask Load(PageContext c)
    {
        var ai = await c.Run(readAi, default);
        if (!ai.Ok) { c.Fail(ai.Error!); return; }
        _ai = ai.Value;
        var mine = await c.Run(readSettings, default);
        if (!mine.Ok) { c.Fail(mine.Error!); return; }
        _reminder = !(mine.Value.TryGetValue(ReminderSender.SettingKey, out var json) && json == "false");   // on until the person switches it off
    }

    /// <summary>The switch of the monthly reminder (2e): post, then redirect with a hint (post-redirect-get).</summary>
    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var result = await c.Run(save, new SaveSettingsInput([SettingChange.Flag(ReminderSender.SettingKey, form.Get("reminder_monthly") == "1")]));
        return result.Ok ? PageResult.Redirect("/settings", "settings.saved") : PageResult.From(result.Error!);
    }

    public override void Define(PageBody page)
    {
        page.Title("settings.title").Layout("narrow stack");
        page.Add(new SettingsAreas());
        page.Add(new AiCard(Form, _ai, "/settings"));
        page.Add(new Card("reminder.title",
            new Muted("reminder.intro"),
            new Form("/settings",
                new FormSwitch("reminder_monthly", "reminder.enable", Form, _reminder, "reminder.enable_hint"),
                new El(Tag.Div, new Button("common.save") { IconName = Ic.Check }).Class("form-actions"))));
    }
}
