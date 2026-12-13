using Base.Core;
using Base.Ui;
using HomeUtilities.Logic;
using HomeUtilities.Service;
using HomeUtilities.Yearly;

namespace HomeUtilities.ReadPages;

/// <summary>
/// The reading page: the last value of every meter and a form for a new reading (docs/ARCHITECTURE.md section 6, www/reading-card.js). The check of <see cref="Checks.Check"/> runs on the server before anything is saved:
/// a block shows its words and saves nothing, a warning asks once for a tick. A saved reading leads back to this page (post, redirect, get), so a reload writes nothing twice.
/// </summary>
[Page("/ablesen", "readings.write", MaxBody = 8192)]
[Budget(Kb = 100)]   // declared: the store (IHomeStore) opens its own connection for each of its calls, which the budget counts as connections of the request
public sealed class ReadPage(IHomeStore store, TimeProvider clock) : Page
{
    private List<MeterRow> _rows = [];
    private bool _noConfig, _mayImport;
    private (string Date, string Time) _now;
    private ReadResult? _answer;
    private string? _problem;

    public override async ValueTask Load(PageContext c)
    {
        var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
        _now = ReadModel.Now(now);
        _mayImport = c.Allows("base.settings");
        var config = await store.ConfigAsync(c.Ct);
        if (config is null) { _noConfig = true; return; }
        try { _rows = ReadModel.Overview(config, await store.ReadingsAsync(c.Ct), await store.SensorHoursAsync(c.Ct), now); }
        catch (InvalidOperationException e) { _problem = e.Message; }
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var input = new ReadInput(form.Get("meter"), form.Get("value"), form.Get("date"), form.Get("time"), form.Get("new_meter") == "on", form.Get("serial"), form.Get("confirm") == "on");
        var answer = await ReadModel.SaveAsync(store, input, c.Caller!.UserId, clock.GetUtcNow().ToUnixTimeMilliseconds(), c.Ct);
        _answer = answer;
        return answer.Outcome switch
        {
            ReadOutcome.Saved when answer.Preview is { } off && input.Meter == "strom" => PageResult.Redirect("/ablesen", "read.saved_preview", [("n", off)]),
            ReadOutcome.Saved => PageResult.Redirect("/ablesen", "read.saved"),
            ReadOutcome.NoSettings => PageResult.Fail(Error.Conflict("read.nosettings", "No settings yet.")),
            ReadOutcome.Warned => PageResult.ShowAgain(new Error(ErrorKind.Invalid, "read.warn", answer.Message ?? "", new Dictionary<string, string> { ["confirm"] = "warn" })),
            _ => PageResult.From(new Error(ErrorKind.Invalid, "read.invalid", answer.Message ?? "Check the fields.", answer.Fields)),
        };
    }

    public override void Define(PageBody page)
    {
        page.Title("read.title").Sub("read.sub").Layout("columns");
        if (_noConfig || _problem is not null)
        {
            page.Add(YearSections.NoData(_noConfig, _problem, _mayImport));
            return;
        }
        _ = Form.Problem;   // the page places the words of a failed check itself (below)
        foreach (var row in _rows) page.Add(Overview(row));
        page.Add(NewReading());
    }

    private static IComponent Overview(MeterRow r)
    {
        var parts = new List<IComponent> { new BlockTitle(new T("read.meter_" + r.Meter.Id)) };
        if (r.Last is not { } last)
        {
            parts.Add(new El(Tag.P, new T("read.none")).Class("muted"));
            return new Card(null, [.. parts]);
        }
        parts.Add(new NumberStrip("year.numbers", new NumberBox(Ic.Activity, De.Reading(last.V, r.Meter.Unit), "read.last")));
        var line = new List<IComponent> { new Say("read.taken_on", ("date", De.Day(last.T))) };
        if (r.Plus is { } plus && r.Days is { } days)
        {
            line.Add(new El(Tag.Br));
            line.Add(new Say(days == 1 ? "read.plus_day" : "read.plus_days", ("plus", De.Num(plus, 3)), ("unit", r.Meter.Unit), ("days", days.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }
        if (r.Today is { } today) { line.Add(new El(Tag.Br)); line.Add(new El(Tag.Strong, new Say("read.today", ("kwh", De.Num(Math.Floor(today + 0.5m)))))); }
        else if (r.Meter.Note is not null && r.Meter.Id == "strom") { line.Add(new El(Tag.Br)); line.Add(new T("read.note_strom")); }
        parts.Add(new El(Tag.P, [.. line]).Class("muted"));
        parts.Add(new LinkButton("/ablesen/" + r.Meter.Id + "/delete", "read.delete_last", ButtonKind.QuietDanger) { IconName = Ic.Trash });
        return new Card(null, [.. parts]);
    }

    private IComponent NewReading()
    {
        var meters = Meters.All.Select(m => new Choice(m.Id, "read.meter_" + m.Id)).ToArray();
        var parts = new List<IComponent>();
        if (_answer is { Message: { Length: > 0 } words, Outcome: ReadOutcome.Blocked or ReadOutcome.Warned } a)
        {
            parts.Add(new Notice(a.Outcome == ReadOutcome.Blocked ? "danger" : "warn", new Text(words)));
            if (a.Before is { } before) parts.Add(new El(Tag.P, new Say("read.before", ("value", De.Num(before.V, 3)), ("date", De.Day(before.T)))).Class("muted"));
        }
        parts.Add(new FormSegmented("meter", "read.meter", Form, meters));
        parts.Add(new FormControl("value", "read.value", Form, ControlKind.Text, 20).Hints(autocomplete: "off", inputmode: "decimal").Required());
        parts.Add(new FormControl("date", "read.date", Form, ControlKind.Date, start: _now.Date).Required());
        parts.Add(new FormControl("time", "read.time", Form, ControlKind.Time, start: _now.Time).Required());
        parts.Add(new FoldCard("read.more",
            new FormControl("serial", "read.serial", Form, ControlKind.Text, 40).Hints(autocomplete: "off"),
            new FormCheck("new_meter", "read.new_meter", Form)) { Open = Form.Entered });
        if (_answer is { Outcome: ReadOutcome.Warned }) parts.Add(new FormCheck("confirm", "read.confirm", Form));
        parts.Add(new Button("read.save", true) { Wide = true, IconName = Ic.Check });
        return new Card("read.new_title", new Form("/ablesen", [.. parts]) { Id = "read-form" }) { Wide = true };
    }
}
