using Base.Core;
using Base.Ui;
using HomeUtilities.Logic;
using HomeUtilities.Service;
using HomeUtilities.Yearly;
using LogicMeter = HomeUtilities.Logic.Meter;

namespace HomeUtilities.ReadPages;

/// <summary>The question before the newest reading of a meter is deleted ("Letzte löschen"). The page names the reading it asked about; if a newer one arrived meanwhile, nothing is deleted (as the card said).</summary>
[Page("/ablesen/{meter}/delete", "readings.write", MaxBody = 4096)]
public sealed class ReadDeletePage(IHomeStore store) : Page
{
    private LogicMeter? _meter;
    private StoredReading? _last;

    public override async ValueTask Load(PageContext c)
    {
        _meter = Meters.All.FirstOrDefault(m => m.Id == c.Route("meter"));
        if (_meter is null) { c.Fail(Error.NotFound()); return; }
        _last = await store.LastReadingAsync(_meter.Id, c.Ct);
        if (_last is null) c.Fail(Error.NotFound());
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var meter = c.Route("meter") ?? "";
        if (!await ReadModel.DeleteLastAsync(store, meter, form.Get("seen"), c.Caller!.UserId, c.Ct))
            return PageResult.Fail(Error.Conflict("read.stale", "There are newer values now."));
        return PageResult.Redirect("/ablesen", "read.deleted");
    }

    public override void Define(PageBody page)
    {
        var last = _last!;
        var meter = _meter!;
        page.AddDialog(new Confirm("read.del_title", "read.del_question", null, null, "read.del_confirm", "/ablesen/" + meter.Id + "/delete", "/ablesen")
        {
            Fields = [("seen", last.TakenAt.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture))],
            QuestionValues = [("name", meter.Name), ("value", De.Reading(last.Value, meter.Unit)), ("date", De.Day(last.TakenAt.ToUnixTimeMilliseconds()))],
            IconName = Ic.Trash,
        });
    }
}
