using Base.Ui;
using HomeUtilities.Service;

namespace HomeUtilities.Yearly;

/// <summary>
/// The year page: what the Home Assistant card showed, section by section, from the household's readings (docs/ARCHITECTURE.md section 6). The figures come from <see cref="YearModel"/>, the sections are written by <see cref="YearSections"/>.
/// The year and the month chart are chosen in the address (<c>?year=2026&amp;pick=strom</c>), so the page works without script and shows the same after a reload.
/// </summary>
[Page("/", "readings.read")]
[Budget(Kb = 160)]   // twelve months of two years in a chart with its hidden table, five meter cards and the tables: more than a list of rows, but one request
public sealed class YearPage(IHomeStore store, TimeProvider clock) : Page
{
    private YearView? _view;
    private string? _problem;
    private bool _noConfig, _mayImport;
    private string _pick = "euro";

    public override async ValueTask Load(PageContext c)
    {
        var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
        _mayImport = c.Allows("base.settings");
        var data = await YearModel.LoadAsync(store, c.Ct);
        if (data is null) { _noConfig = true; return; }
        try
        {
            _view = YearModel.Build(data, YearModel.ChooseYear(data, c.QueryInt("year"), now), now);
            _pick = c.Query("pick") is { } pick && _view.Months.ContainsKey(pick) ? pick : "euro";
        }
        catch (InvalidOperationException e)
        {
            _problem = e.Message;   // "Preise fehlen für …": the settings are there but not complete
        }
    }

    public override void Define(PageBody page)
    {
        page.Title("year.title").Sub("year.sub").Layout("columns");
        if (_view is null)
        {
            page.Add(YearSections.NoData(_noConfig, _problem, _mayImport));
            return;
        }
        YearSections.Write(page, _view, _pick);
    }
}
