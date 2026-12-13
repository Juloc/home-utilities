using Base.Accounts;
using Base.Core;
using Base.Service;
using Base.Ui;
using HomeUtilities.Logic;
using HomeUtilities.Service;

namespace HomeUtilities.Prices;

/// <summary>
/// The question before the newest price of a list goes (decision 485): the page names the meter, the list and the price. Without script it is a page, with script a dialog over the prices. The old doc stays in the history.
/// </summary>
[Page(Address, BasePermissions.Settings, MaxBody = 4096)]
public sealed class RemovePage(ReadPrices read, RemoveNewestPrice remove) : Page
{
    public const string Address = "/einstellungen/preise/entfernen";

    private string _meter = "", _list = "", _from = "", _what = "";

    public override async ValueTask Load(PageContext c)
    {
        _meter = c.Query("meter") ?? "";
        _list = c.Query("list") ?? "";
        var result = await c.Run(read, default(None));
        if (!result.Ok) { c.Fail(result.Error!); return; }
        var m = result.Value.Meters.FirstOrDefault(x => x.MeterId == _meter);
        var rows = _list switch { "unit" => m?.UnitPrices, "day" => m?.DayPrices, _ => null };
        if (m is null || rows is not { Count: > 0 }) { c.Fail(Error.NotFound()); return; }
        var newest = rows[^1];
        _from = newest.From;
        _what = $"{m.Name}, {newest.From}: {newest.Value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}";
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var result = await c.Run(remove, new PriceList(form.Get("meter"), form.Get("list"), form.Get("from")));
        return result.Ok ? PageResult.Redirect(PricesPage.Address, "hint.saved") : PageResult.From(result.Error!);
    }

    public override void Define(PageBody page) =>
        page.Title("prices.remove_title").AddDialog(new Confirm("prices.remove_title", "prices.remove_question", "name", _what, "prices.remove", Address, PricesPage.Address)
        {
            IconName = Ic.Trash,
            Fields = [("meter", _meter), ("list", _list), ("from", _from)],
        });
}
