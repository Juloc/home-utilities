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

    private string KindKey => _list == "day" ? "prices.day" : "prices.unit";

    public override async ValueTask Load(PageContext c)
    {
        // the form posts to the same address with the same query, so an answer that shows the dialog again loads the same list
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
        if (result.Ok) return PageResult.Redirect(PricesPage.Address, "hint.saved");
        // what the logic refuses (last price, price changed) is shown in the dialog again, not on a plain error page (as base's PasskeyPages)
        return result.Error!.Kind == ErrorKind.Invalid ? PageResult.Again(result.Error) : PageResult.Fail(result.Error);
    }

    // a DialogCard of the base, not Confirm: Confirm shows no problem of no field, and the question must be able to say why nothing was removed
    public override void Define(PageBody page)
    {
        const string id = "confirm-form";
        page.Title("prices.remove_title").AddDialog(new DialogCard("prices.remove_title", PricesPage.Address,
            [
                new ProblemNotice(Form.Problem),
                new Muted(KindKey),
                new Muted(new Say("prices.remove_question", ("name", _what))),
                new Form($"{Address}?meter={Uri.EscapeDataString(_meter)}&list={Uri.EscapeDataString(_list)}", new HiddenField("meter", _meter), new HiddenField("list", _list), new HiddenField("from", _from)) { Id = id, Layout = "" },
            ],
            [],
            [new LinkButton(PricesPage.Address, "common.cancel", ButtonKind.Quiet) { IconName = Ic.X }, new Button("prices.remove", ButtonKind.Danger) { FormId = id, IconName = Ic.Trash }],
            size: 's'));
    }
}
