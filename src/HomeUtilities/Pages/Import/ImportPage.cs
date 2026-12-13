using System.Globalization;
using Base.Accounts;
using Base.Core;
using Base.Ui;
using HomeUtilities.Data.Import;
using HomeUtilities.Logic;
using HomeUtilities.Service.Import;

namespace HomeUtilities.Import;

/// <summary>
/// The import of a Home Assistant export file (docs/ARCHITECTURE.md section 5, docs/IMPORT-FORMAT.md), for the owner of the settings: 1. the file goes up (<c>FileDrop</c>, 32 MiB) and is kept for one hour
/// (<see cref="StoreImport"/>); 2. the preview shows readings per meter, sensor hours, the check of the settings and the row check against Home Assistant's day rows (<see cref="ReadImport"/>); 3. "Übernehmen" writes it all in one
/// transaction (<see cref="ApplyImport"/>; its button is the confirmation of the step-up). It works without script: every step is a form the browser sends. The preview is a plain address (<c>?p=</c>) that only its owner can open.
/// </summary>
[Page("/import", BasePermissions.Settings, MaxBody = ImportPage.BodyLimit)]
public sealed class ImportPage(StoreImport store, ReadImport read, ApplyImport apply, CancelImport cancel) : Page
{
    private const string Action = "/import";
    private const string FileField = "file";

    /// <summary>32 MiB for the file and a little for the form around it.</summary>
    public const int BodyLimit = StoreImport.MaxBytes + 64 * 1024;

    // German number signs written by hand: the container runs without ICU (globalization-invariant), so no culture but the invariant one exists
    private static readonly NumberFormatInfo De = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = ".", NumberGroupSizes = [3] };

    private ImportPreview? _preview;
    private Guid _id;
    private string? _problem, _detail;
    private bool _gone;

    /// <summary>The codes the page has a text for (<c>import.err.&lt;code&gt;</c>); anything else shows <c>failed</c>.</summary>
    private static readonly HashSet<string> Known = ["not_json", "wrong_format", "version", "bad_config", "unknown_meter", "bad_reading", "bad_points", "too_many", "gone", "config_invalid", "no_file", "too_large"];

    public override async ValueTask Load(PageContext c)
    {
        if (c.Query("gone") == "1") _gone = true;
        if (c.QueryGuid("p") is not { } id) return;
        var result = await c.Run(read, id);
        if (result.Ok) { _id = id; _preview = result.Value; }
        else _gone = true;          // expired, not yours or never there: all the same to the person
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        if (Ids.TryParse(form.Get("p"), out var id))
        {
            if (form.Get("do") == "cancel") { await c.Run(cancel, id); return PageResult.Redirect(Action); }
            var done = await c.Run(apply, id);
            if (done.Ok) return PageResult.Redirect(Action, "import.applied", [("readings", done.Value.Readings), ("hours", done.Value.Hours)]);
            if (done.Error!.Code == "config_invalid") return PageResult.Redirect(Action + "?p=" + id);
            if (done.Error.Code == "import.gone") return PageResult.Redirect(Action + "?gone=1");
            return PageResult.From(done.Error);       // the step-up leads to the confirm page and back
        }

        var file = c.Request.Form.Files.GetFile(FileField);
        if (file is null || file.Length == 0) return Problem("no_file", null);
        if (file.Length > StoreImport.MaxBytes) return Problem("too_large", null);
        var bytes = new byte[file.Length];
        await using (var stream = file.OpenReadStream())
            await stream.ReadExactlyAsync(bytes, c.Ct);
        var stored = await c.Run(store, new ImportUpload(bytes));
        if (stored.Ok) return PageResult.Redirect(Action + "?p=" + stored.Value);
        return Problem(stored.Error!.Code, stored.Error.Message);
    }

    private PageResult Problem(string code, string? detail)
    {
        (_problem, _detail) = (Known.Contains(code) ? code : "failed", detail);
        return PageResult.Render();
    }

    // ---- the parts

    private static string Count(int n) => n.ToString("N0", De);

    private static string Number(decimal d) => d.ToString("N2", De);

    private sealed record MeterRow(string Name, MeterPlan Plan);

    private static readonly Column<MeterRow>[] MeterColumns =
    [
        new("import.col.meter", static (ref Html h, MeterRow r) => h.Text(r.Name)),
        new("import.col.new", static (ref Html h, MeterRow r) => h.Number(r.Plan.New)) { End = true },
        new("import.col.there", static (ref Html h, MeterRow r) => h.Number(r.Plan.AlreadyThere)) { End = true },
        new("import.col.changed", static (ref Html h, MeterRow r) => h.Number(r.Plan.Changed)) { End = true },
        new("import.col.deleted", static (ref Html h, MeterRow r) => h.Number(r.Plan.SkippedDeleted)) { End = true },
        new("import.col.duplicates", static (ref Html h, MeterRow r) => h.Number(r.Plan.Replaced + r.Plan.FileDuplicates)) { End = true },
        new("import.col.removed", static (ref Html h, MeterRow r) => h.Number(r.Plan.Removed)) { End = true },
    ];

    private static readonly Column<SensorPlan>[] SensorColumns =
    [
        new("import.col.sensor", static (ref Html h, SensorPlan r) => h.Text(r.Id)) { Wrap = true },
        new("import.col.hours", static (ref Html h, SensorPlan r) => h.Number(r.Hours)) { End = true },
        new("import.col.new", static (ref Html h, SensorPlan r) => h.Number(r.New)) { End = true },
        new("import.col.changed", static (ref Html h, SensorPlan r) => h.Number(r.Changed)) { End = true },
    ];

    private static readonly Column<RowDiff>[] DiffColumns =
    [
        new("import.col.statistic", static (ref Html h, RowDiff r) => h.Text(r.Id)) { Wrap = true },
        new("import.col.year", static (ref Html h, RowDiff r) => h.Text(r.Year.ToString(CultureInfo.InvariantCulture))),
        new("import.col.app", static (ref Html h, RowDiff r) => h.Text(Number(r.App))) { End = true },
        new("import.col.ha", static (ref Html h, RowDiff r) => h.Text(Number(r.HomeAssistant))) { End = true },
        new("import.col.diff", static (ref Html h, RowDiff r) => h.Text(Number(r.Difference))) { End = true },
    ];

    private const int MostDifferences = 100;

    private IComponent Upload() =>
        new Card("import.upload.title",
            new El(Tag.P, new T("import.upload.text")).Class("muted"),
            new El(Tag.P, new T("import.upload.size")).Class("muted"),
            new FileDrop(Action, FileField) { Accept = ".json,application/json", HintKey = "import.upload.hint", SubmitKey = "import.upload.send" });

    private IComponent Notices()
    {
        var parts = new List<IComponent>();
        if (_problem is not null)
            parts.Add(new Notice("danger", new T("import.err." + _problem), _detail is null ? new Text("") : (IComponent)new El(Tag.P, new Text(_detail)).Class("muted")));
        if (_gone) parts.Add(new Notice("warn", new T("import.err.gone")));
        return new El(Tag.Div, [.. parts]).Class("stack");
    }

    private IComponent Summary(ImportPreview p)
    {
        var plan = p.Plan;
        var readingsNew = plan.Meters.Sum(m => m.New);
        var hoursNew = plan.Sensors.Sum(s => s.New + s.Changed);
        return new NumberStrip("import.summary",
            new NumberBox(Ic.Plus, readingsNew, "import.sum.readings"),
            new NumberBox(Ic.Refresh, plan.Changes.Count + plan.Deletes.Count, "import.sum.changed"),
            new NumberBox(Ic.Bolt, hoursNew, "import.sum.hours"));
    }

    private IComponent Readings(ImportPreview p) =>
        new Card("import.readings.title",
            new Table<MeterRow>([.. p.Plan.Meters.Select(m => new MeterRow(Meters.All.First(x => x.Id == m.Meter).Name, m))], MeterColumns, "import.readings.empty"),
            new El(Tag.P, new T("import.readings.note")).Class("muted"));

    private IComponent Sensors(ImportPreview p) =>
        new Card("import.sensors.title", new Table<SensorPlan>([.. p.Plan.Sensors], SensorColumns, "import.sensors.empty"));

    private IComponent ConfigCard(ImportPreview p)
    {
        var state = p.Plan.Config switch { ConfigPlan.New => "import.config.new", ConfigPlan.Changed => "import.config.changed", ConfigPlan.Same => "import.config.same", _ => "import.config.none" };
        var parts = new List<IComponent> { new El(Tag.P, new T(state)) };
        if (p.ConfigErrors.Count > 0)
            parts.Add(new Notice("danger", new T("import.config.errors"), new El(Tag.Ul, [.. p.ConfigErrors.Select(e => (IComponent)new El(Tag.Li, new Text(e)))])));
        else if (p.Plan.Config is ConfigPlan.New or ConfigPlan.Changed)
            parts.Add(new Notice("ok", new T("import.config.good")));
        return new Card("import.config.title", [.. parts]);
    }

    private IComponent RowCheckCard(ImportPreview p)
    {
        var r = p.RowCheck;
        var parts = new List<IComponent>();
        if (r.Skipped is not null) parts.Add(new Notice("warn", new T("import.rows.skipped." + r.Skipped)));
        else
        {
            parts.Add(r.Differences.Count == 0
                ? new Notice("ok", new Say("import.rows.same", ("totals", Count(r.Totals)), ("ids", Count(r.Ids))))
                : new Notice("warn", new Say("import.rows.differ", ("count", Count(r.Differences.Count)), ("totals", Count(r.Totals)))));
            if (r.Differences.Count > 0)
            {
                parts.Add(new Table<RowDiff>([.. r.Differences.Take(MostDifferences)], DiffColumns, "import.rows.empty"));
                if (r.Differences.Count > MostDifferences) parts.Add(new El(Tag.P, new Say("import.rows.more", ("count", Count(r.Differences.Count - MostDifferences)))).Class("muted"));
            }
        }
        return new Card("import.rows.title", [.. parts]);
    }

    private IComponent Buttons(ImportPreview p)
    {
        var stop = p.ConfigErrors.Count > 0;
        var nothing = p.Plan.ChangesNothing;
        var applyPart = stop || nothing
            ? new Notice(stop ? "danger" : "ok", new T(stop ? "import.apply.blocked" : "import.apply.nothing"))
            : (IComponent)new Form(Action, new HiddenField("p", _id.ToString()), new HiddenField("do", "apply"),
                new El(Tag.P, new T("stepup.for.import.apply")).Class("muted"),
                new Button("import.apply", ButtonKind.Primary) { IconName = Ic.Check }) { Confirms = "import.apply" };
        var cancelPart = new Form(Action, new HiddenField("p", _id.ToString()), new HiddenField("do", "cancel"), new Button("common.cancel", ButtonKind.Quiet) { IconName = Ic.X }) { Layout = "" };
        return new Card("import.apply.title",
            new El(Tag.P, new T("import.apply.text")).Class("muted"),
            applyPart, cancelPart);
    }

    public override void Define(PageBody page)
    {
        page.Title("import.title").Sub("import.sub").Back("/settings").Layout("stack");
        if (_problem is not null || _gone) page.Add(Notices());
        if (_preview is null) { page.Add(Upload()); return; }
        page.Add(Summary(_preview));
        page.Add(Readings(_preview));
        page.Add(Sensors(_preview));
        page.Add(ConfigCard(_preview));
        page.Add(RowCheckCard(_preview));
        page.Add(Buttons(_preview));
    }
}
