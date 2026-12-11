using Base.Ui;

namespace HomeUtilities.Home;

/// <summary>Placeholder of the year page (built in a later step); it exists so the app has one page of its own.</summary>
[Page("/", "readings.read")]
public sealed class HomePage : Page
{
    public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

    public override void Define(PageBody page)
    {
        page.Title("year.title").Add(new El(Tag.P, new T("year.sub")));
    }
}
