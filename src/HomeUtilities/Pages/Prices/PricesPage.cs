using Base.Accounts;
using Base.Core;
using Base.Service;
using Base.Ui;
using HomeUtilities.Logic;
using HomeUtilities.Service;

namespace HomeUtilities.Prices;

/// <summary>
/// /einstellungen/preise: the prices and fees of the home. Per meter the price per unit and per day (oldest first), per year the monthly fee, and three forms: add a price from a date, set the fee of a year, and (a link to its
/// own question) remove the newest price. Every change keeps the config valid and the old doc in the history (<see cref="PriceSave"/>). One service call to show it; a post is one more.
/// </summary>
[Page(Address, BasePermissions.Settings, MaxBody = 4096)]
public sealed class PricesPage(ReadPrices read, AddPrice add, SetYearFee setFee, TimeProvider clock) : Page
{
    public const string Address = "/einstellungen/preise";

    private PricesView _view = new(false, [], []);

    private static readonly Column<PriceLine>[] PriceColumns =
    [
        new("prices.col.from", static (ref Html h, PriceLine r) =>
        {
            // the date in the person's language (base's date writer); a date the config holds in another shape stays as it is
            if (DateOnly.TryParseExact(r.From, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var day)) h.ShortDate(day);
            else h.Text(r.From);
        }),
        new("prices.col.price", static (ref Html h, PriceLine r) => h.Num((double)r.Value, Math.Clamp(ConfigEdit.Decimals(r.Value), 2, ConfigEdit.MaxDecimals))),
    ];

    private static readonly Column<YearFee>[] FeeColumns =
    [
        new("prices.col.year", static (ref Html h, YearFee r) => h.Number(r.Year)),
        new("prices.col.fee", static (ref Html h, YearFee r) => { if (r.Fee is { } f) h.Num((double)f, Math.Clamp(ConfigEdit.Decimals(f), 2, ConfigEdit.MaxDecimals)); }),
    ];

    public override async ValueTask Load(PageContext c)
    {
        var result = await c.Run(read, default(None));
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _view = result.Value;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var done = c.Query("do") switch
        {
            "add" => (await c.Run(add, new NewPrice(form.Get("meter"), form.Get("list"), form.Get("from"), form.Get("value")))).Error,
            "fee" => (await c.Run(setFee, new NewFee(form.Get("year"), form.Get("fee")))).Error,
            _ => Error.NotFound(),
        };
        // a wrong field shows the form again; a problem of no field (the config would be invalid) shows the same, as a notice at the top, with what was typed (as base's PasskeyPages)
        if (done is null) return PageResult.Redirect(Address, "hint.saved");
        return done.Kind == ErrorKind.Invalid ? PageResult.Again(done) : PageResult.Fail(done);
    }

    private IComponent MeterCard(MeterPrices m)
    {
        var parts = new List<IComponent> { new El(Tag.H3, new Text(m.Name)) };
        foreach (var (list, key, rows) in new[] { ("unit", "prices.unit", m.UnitPrices), ("day", "prices.day", m.DayPrices) })
        {
            parts.Add(new El(Tag.P, new T(key)).Class("muted"));
            parts.Add(new Table<PriceLine>(rows, PriceColumns, "prices.none"));
            if (rows.Count > 0 && !(list == "unit" && rows.Count == 1))
                parts.Add(new LinkButton($"{RemovePage.Address}?meter={m.MeterId}&list={list}", "prices.remove", ButtonKind.Quiet) { IconName = Ic.Trash, Dialog = true });
        }
        return new Card(null, [.. parts]);
    }

    private IComponent AddForm()
    {
        var meters = Meters.All.Select(m => new Choice(m.Id, "", Text: m.Name)).ToArray();
        Choice[] lists = [new("unit", "prices.unit"), new("day", "prices.day")];
        return new Card("prices.add", new Form(Address + "?do=add",
            new FormSelect("meter", "prices.meter", Form, meters, meters[0].Value),
            new FormSelect("list", "prices.list", Form, lists, "unit"),
            new FormControl("from", "prices.from", Form, ControlKind.Date).Required().Hint("prices.from_hint"),
            new FormControl("value", "prices.value", Form, maxLength: 12).Required().Hints("off", "decimal").Hint("prices.value_hint"),
            new El(Tag.Div, new Button("prices.add_button", ButtonKind.Primary) { IconName = Ic.Check }).Class("cluster").Class("end")) { Id = "price-add" });
    }

    private IComponent FeeForm() => new Card("prices.fees",
        new Table<YearFee>(_view.Years, FeeColumns, "prices.no_fees"),
        new Form(Address + "?do=fee",
            new FormControl("year", "prices.year", Form, maxLength: 4, start: Logic.JsTime.LocalYear(clock.GetUtcNow().ToUnixTimeMilliseconds()).ToString(System.Globalization.CultureInfo.InvariantCulture)).Required().Hints("off", "numeric"),
            new FormControl("fee", "prices.fee", Form, maxLength: 12).Required().Hints("off", "decimal").Hint("prices.fee_hint"),
            new El(Tag.Div, new Button("prices.fee_button", ButtonKind.Primary) { IconName = Ic.Check }).Class("cluster").Class("end")) { Id = "price-fee" });

    public override void Define(PageBody page)
    {
        page.Title("prices.title").Layout("stack");
        if (!_view.HasConfig)
        {
            page.Add(new EmptyState(Ic.Inbox, "prices.no_config", "prices.no_config_text", "/import", "prices.to_import", Ic.Right));
            return;
        }
        // a problem that belongs to no field (the config would be invalid) is shown by the form that was posted (its Id claims it)
        foreach (var m in _view.Meters) page.Add(MeterCard(m));
        page.Add(AddForm());
        page.Add(FeeForm());
    }
}
