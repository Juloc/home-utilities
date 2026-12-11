using Base.Core;
using Base.Service;
using Base.Ui;
using Base.Web;
using Base.Web.Pages;

namespace HomeUtilities.Home;

/// <summary>The settings: the base's areas (look, account, devices, installation) and the person's own switch for the AI. The app has no settings of its own yet.</summary>
[Page("/settings", Permissions.Session, MaxBody = 4096)]
public sealed class SettingsPage(ReadAiState readAi) : Page
{
    private AiState _ai = new(false, false, 0, 0);

    public override async ValueTask Load(PageContext c)
    {
        var ai = await c.Run(readAi, default);
        if (!ai.Ok) { c.Fail(ai.Error!); return; }
        _ai = ai.Value;
    }

    public override void Define(PageBody page)
    {
        page.Title("settings.title").Layout("narrow stack");
        page.Add(new SettingsAreas());
        page.Add(new AiCard(Form, _ai, "/settings"));
    }
}
