using Base.Ui;
using HomeUtilities.Logic;
using Gauge = Base.Ui.Meter;

namespace HomeUtilities.Yearly;

/// <summary>The sections of the year page, in the order of the card (www/year-card.js), each one a card of base parts. Words are text keys (I18N-01); numbers and names of the data are written as values.</summary>
internal static class YearSections
{
    private static readonly string[] MonthShort = ["Jan", "Feb", "Mär", "Apr", "Mai", "Jun", "Jul", "Aug", "Sep", "Okt", "Nov", "Dez"];
    private static readonly string[] MonthLong = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];

    private static (string, string) W(string name, string value) => (name, value);

    private static string Y(int year) => year.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static El Wide(IComponent part) => new El(Tag.Div, part).Class("wide");

    private static El Muted(IComponent words) => new El(Tag.P, words).Class("muted");

    /// <summary>What a person sees before there is anything: no settings yet (the owner imports first) or settings without prices.</summary>
    public static IComponent NoData(bool noConfig, string? problem, bool mayImport)
    {
        var empty = new EmptyState(Ic.Activity, noConfig ? "year.none_title" : "year.broken_title", noConfig ? (mayImport ? "year.none_text_owner" : "year.none_text") : "year.broken_text",
            mayImport ? "/import" : null, mayImport ? "year.none_action" : null, Ic.Right);
        return problem is null ? new Card(null, empty) { Wide = true } : new Card(null, new Notice("warn", new Text(problem)), empty) { Wide = true };
    }

    public static void Write(PageBody page, YearView v, string pick)
    {
        if (v.Payments.Items.Count > 0 || v.Payments.Fee.Now is > 0) page.Add(Payments(v));
        page.Add(Wide(YearTabs(v)));
        if (v.IsPlan)
        {
            if (v.Preview is { } plan) foreach (var card in Preview(plan, v)) page.Add(card);
            else page.Add(new Card(null, new EmptyState(Ic.Calendar, "year.plan_none_title", "year.plan_none_text")) { Wide = true });
            return;
        }
        foreach (var tile in v.Tiles) page.Add(Tile(tile, v.Year));
        page.Add(Wide(new Notice("", new T("year.tiles_note"))));
        if (v.Payback is { } payback) page.Add(Payback(payback, v));
        if (v.Averages is { Items.Count: > 0 } averages) page.Add(Averages(averages, v.Year));
        page.Add(Months(v, pick));
        if (v.House is { } house) page.Add(House(house));
        if (v.Details is { } details) page.Add(Wide(Details(details, v)));
    }

    // ---- "Das zahlst du noch"

    private static IComponent Payments(YearView v)
    {
        var lines = new List<ValueLine>();
        foreach (var i in v.Payments.Items)
        {
            var back = i.Amount < 0;
            var title = new Say(back ? "year.pay_back" : "year.pay_extra", W("year", Y(i.Year)));
            IComponent when = i.Due is { } due
                ? new Say(back ? "year.pay_credit_on" : "year.pay_due_on", W("date", De.Day(due)))
                : new Say(i.Estimate ? "year.pay_expected_est" : "year.pay_expected", W("year", Y(i.Expected ?? i.Year + 1)));
            var money = i.Estimate ? "ca. " + De.Eur(De.Round10(i.Amount ?? 0)) : De.Eur(Math.Abs(i.Amount ?? 0), 2);
            lines.Add(new ValueLine(new El(Tag.Div, new El(Tag.Strong, title), new El(Tag.Div, when).Class("muted")), new El(Tag.Strong, new Text(money))));
        }
        var fee = v.Payments.Fee;
        if (fee.Now is > 0 || fee.Next is > 0)
        {
            var change = fee.Next is > 0 && fee.Next != fee.Now;
            IComponent when = change ? new Say("year.fee_change", W("year", Y(fee.Year + 1)), W("fee", De.Eur(fee.Next!.Value))) : new Say("year.fee_in_year", W("year", Y(fee.Year)));
            lines.Add(new ValueLine(new El(Tag.Div, new El(Tag.Strong, new T("year.fee_title")), new El(Tag.Div, when).Class("muted")), new El(Tag.Strong, new Text(De.Eur(fee.Now is > 0 ? fee.Now.Value : fee.Next!.Value)))));
        }
        IComponent intro = v.Supplier is { } supplier ? new Say("year.pay_sub_supplier", W("supplier", supplier)) : new T("year.pay_sub");
        return new Card("year.pay_title", Muted(intro), new ValuesBox([.. lines])) { Wide = true };
    }

    private static IComponent YearTabs(YearView v)
    {
        var links = new List<NavLink>();
        foreach (var y in v.Years)
        {
            var plan = y > v.ThisYear;
            links.Add(new NavLink(y == v.ThisYear ? "/" : "/?year=" + Y(y), (plan ? "year.tab_plan_" : "year.tab_") + Y(y), y == v.Year));
        }
        return new Tabs("year.tabs", [.. links]);
    }

    // ---- one tile per meter

    private static IComponent Tile(Tile t, int year)
    {
        var c = t.Category;
        var f = t.Figures;
        if (f.None) return new Card(null, new BlockTitle(new Text(c.Name)), Muted(new Say("year.tile_none", W("year", Y(year)))));
        var parts = new List<IComponent> { new BlockTitle(new Text(c.Name)) };
        var boxes = new List<NumberBox> { new(Ic.Activity, De.Amount(f.Use, c.Unit), "year.use"), new(Ic.Coin, De.Eur(f.Cost), c.Solar.Count > 0 ? "year.cost_grid" : "year.cost") };
        var cmp = f.Cmp;
        if (cmp is { Before: > 0.05m } && Change(cmp.Now, cmp.Before) is { } change) boxes.Add(new NumberBox(Ic.Activity, change.Text, "year.vs_before") { Change = change });
        parts.Add(new NumberStrip("year.numbers", [.. boxes]));
        parts.Add(Muted(new Say(t.Running ? "year.cost_until" : "year.cost_in", W("date", De.Short(f.Last)), W("year", Y(year)))));
        if (t.SolarKwh is { } solar) parts.AddRange(Solar(f.Use, solar, t.SolarFirst!.Value));
        if (cmp is not null)
        {
            var top = (double)Math.Max(Math.Max(cmp.Now, cmp.Before), 0.001m);
            parts.Add(new El(Tag.Div,
                new Gauge((double)Math.Max(cmp.Now, 0), top) { LabelText = Y(year), Text = De.Amount(cmp.Now, c.Unit) },
                new Gauge((double)Math.Max(cmp.Before, 0), top) { LabelText = Y(year - 1), Text = De.Amount(cmp.Before, c.Unit), Cat = 9 }));
            var whole = De.Short(cmp.From) == "1.1." && De.Short(cmp.To) == "31.12.";
            parts.Add(Muted(whole
                ? new Say("year.cmp_whole", W("now", De.Eur(cmp.Cost)), W("before", De.Eur(cmp.CostBefore)))
                : new Say("year.cmp_days", W("from", De.Short(cmp.From)), W("to", De.Short(cmp.To)), W("now", De.Eur(cmp.Cost)), W("before", De.Eur(cmp.CostBefore)))));
        }
        else parts.Add(Muted(new Say("year.cmp_" + t.NoComparison, W("year", Y(year - 1)))));
        parts.Add(Muted(Price(t, c)));
        return new Card(null, [.. parts]);
    }

    private static NumberChange? Change(decimal now, decimal before)
    {
        var p = De.Percent(now, before);
        return p == 0 ? new NumberChange("0 %", ChangeDirection.Flat) : new NumberChange(De.Num(Math.Abs(p)) + " %", p < 0 ? ChangeDirection.Down : ChangeDirection.Up, p < 0 ? "ok" : "danger");
    }

    private static IComponent Price(Tile t, Category c)
    {
        var joined = string.Join(" → ", t.Prices.Select(p => c.Unit == "kWh" ? De.Num(p * 100, 1) : De.Num(p, 2)));
        return new Say(c.Unit == "kWh" ? "year.price_kwh" : "year.price_water", W("price", joined));
    }

    /// <summary>Electricity: what the meter counted (feed-in already taken off) plus the solar fed into the home is what the household really used.</summary>
    private static IEnumerable<IComponent> Solar(decimal grid, decimal solar, long first)
    {
        yield return new Facts(("year.from_grid", new Text(De.Num(grid) + " kWh")), ("year.from_solar", new Text("+ " + De.Num(solar) + " kWh")), ("year.used_together", new El(Tag.Strong, new Text(De.Num(grid + solar) + " kWh"))));
        var late = JsTime.LocalFields(first) is { Month0: > 0 } or { Day: > 7 };
        yield return Muted(late ? new Say("year.solar_note_late", W("date", De.Day(first))) : (IComponent)new T("year.solar_note"));
    }

    // ---- "Dein Solar"

    private static IComponent Payback(PaybackResult p, YearView v)
    {
        var parts = new List<IComponent> { new BlockTitle(new T("year.solar_title")) };
        var costs = new FoldCard("year.solar_costs", Lines.Of([.. p.Items.Select(i => new Line(i.Name, [De.Eur(i.Eur, 2)])), new Line("", [De.Eur(p.Cost, 2)], Sum: true, NameKey: "year.together")], "year.col_item", "year.col_amount"));
        if (!p.Years.Any(y => y.Kwh > 0))
        {
            parts.Add(new El(Tag.P, new T("year.solar_none")));
            if (v.SolarSince is { } since) parts.Add(Muted(new Say("year.solar_since", W("date", De.Day(since + "T00:00:00")))));
            parts.Add(costs);
            return new Card(null, [.. parts]) { Wide = true };
        }
        var share = (int)Math.Min(100, Math.Max(0, p.Saved / p.Cost * 100));
        parts.Add(new NumberStrip("year.numbers", new NumberBox(Ic.Coin, De.Eur(p.Saved), "year.solar_saved"), new NumberBox(Ic.Coin, De.Eur(p.Cost), "year.solar_cost")));
        parts.Add(new Gauge(share, 100) { LabelKey = "year.solar_paid", Text = share + " %" });
        var rest = new List<IComponent>();
        if (p.Left > 0)
        {
            rest.Add(new Say("year.solar_left", W("left", De.Eur(p.Left))));
            if (p.Done is { } done)
            {
                rest.Add(new Text(" "));
                rest.Add(new Say("year.solar_done_by", W("perYear", De.Eur(p.PerYear ?? 0)), W("year", Y(JsTime.LocalYear(done)))));
                if (p.Mixed) { rest.Add(new Text(" ")); rest.Add(new T("year.solar_mixed")); }
            }
        }
        else rest.Add(new Say("year.solar_paid_off", W("over", De.Eur(-p.Left))));
        parts.Add(new El(Tag.P, [.. rest]));
        parts.Add(Lines.Of([.. p.Years.Select(y => new Line(Y(y.Year), [De.Num(y.Kwh) + " kWh", De.Eur(y.Eur)]))], "year.col_year", "year.col_solar", "year.col_saved"));
        parts.Add(Muted(p.First is { } first ? new Say("year.solar_note_from", W("date", De.Day(first))) : (IComponent)new T("year.solar_note_price")));
        parts.Add(costs);
        return new Card(null, [.. parts]) { Wide = true };
    }

    // ---- "Im Vergleich zu anderen"

    private static IComponent Averages(AveragesView a, int year)
    {
        var parts = new List<IComponent>();
        parts.Add(Muted(new El(Tag.Span, new Text(a.About is { Length: > 0 } about ? about + " · " : ""), a.Running ? new T("year.avg_running") : (IComponent)new Say("year.avg_year", W("year", Y(year))))));
        foreach (var item in a.Items)
        {
            var top = (double)Math.Max(Math.Max(item.You, item.PerYear), 0.001m);
            parts.Add(new BlockTitle(new Text(item.Name)));
            parts.Add(new El(Tag.Div,
                new Gauge((double)item.You, top) { LabelKey = "year.you", Text = De.Amount(item.You, item.Unit) },
                new Gauge((double)item.PerYear, top) { LabelKey = "year.usual", Text = De.Amount(item.PerYear, item.Unit), Cat = 9 }));
            if (item.PerYear > 0.05m)
            {
                var p = De.Percent(item.You, item.PerYear);
                parts.Add(Muted(new Say(p == 0 ? "year.avg_same" : p < 0 ? "year.avg_less" : "year.avg_more", W("percent", De.Num(Math.Abs(p))))));
            }
            var tail = new List<IComponent> { new Text(item.Source ?? "") };
            if (item.Meters.Contains("strom") && a.WithSolar) { tail.Add(new Text(" ")); tail.Add(new T("year.avg_with_solar")); }
            if (item.Old.Count > 0) { tail.Add(new Text(" ")); tail.Add(new Say("year.avg_old", W("names", string.Join(", ", item.Old)), W("year", Y(year - 1)))); }
            parts.Add(Muted(new El(Tag.Span, [.. tail])));
        }
        return new Card("year.avg_title", [.. parts]) { Wide = true };
    }

    // ---- "Monat für Monat"

    private static IComponent Months(YearView v, string pick)
    {
        var euro = pick == "euro";
        var category = v.Tiles.FirstOrDefault(t => t.Category.Id == pick)?.Category;
        var series = v.Months[pick];
        var water = category?.Unit == "m³";
        double Scale(decimal x) => (double)(water ? x * 1000 : x);
        Func<double, string> format = euro ? x => De.Eur((decimal)x) : water ? x => De.Amount((decimal)x / 1000, "m³") : x => De.Amount((decimal)x, "kWh");
        var picks = new List<NavLink> { new(Link(v, "euro"), "year.pick_euro", euro) };
        picks.AddRange(v.Tiles.Select(t => new NavLink(Link(v, t.Category.Id), "year.pick_" + t.Category.Id, t.Category.Id == pick)));
        var parts = new List<IComponent> { new BlockTitle(new T("year.months_title")), new Capsule("year.pick", [.. picks]) };
        if (series.Now.All(x => x <= 0) && series.Before.All(x => x <= 0)) parts.Add(Muted(new T("year.months_none")));
        else
        {
            var points = Enumerable.Range(0, 12).Select(m => new ChartPoint(MonthShort[m], [Scale(series.Now[m]), Scale(series.Before[m])], MonthLong[m])).ToList();
            parts.Add(new Chart("months", [new ChartSeries(Y(v.Year), 0), new ChartSeries(Y(v.Year - 1), 9)], points) { Kind = ChartKind.Bars, Format = format });
            if (series.Before.All(x => x <= 0)) parts.Add(Muted(new Say("year.months_no_before", W("year", Y(v.Year - 1)))));
            if (v.Year == v.ThisYear) parts.Add(new Notice("", new Say("year.month_running", W("month", MonthLong[v.PickedMonth]), W("year", Y(v.Year)))));
        }
        parts.Add(Muted(new T("year.months_note")));
        return new Card(null, [.. parts]) { Wide = true };
    }

    private static string Link(YearView v, string pick) => "/?" + (v.Year == v.ThisYear ? "" : "year=" + Y(v.Year) + "&") + "pick=" + pick;

    // ---- "Hausabrechnung"

    private static IComponent House(HouseView h)
    {
        var rows = new List<Line>();
        IComponent sub;
        string feeLine(decimal fee) => De.Eur(fee);
        if (h.Real is { } real)
        {
            sub = new T("year.house_real");
            rows.AddRange(real.Lines.Select(l => new Line(l.Name, [De.Eur(l.Eur)])));
            if (real.Paid is { } paid) rows.Add(new Line("", ["− " + De.Eur(paid)], NameKey: "year.house_paid"));
            rows.Add(new Line("", [De.Eur(Math.Abs(real.Result), 2)], real.Due is not null ? "year.house_due" : null, real.Due is { } d ? [W("date", De.Day(d))] : null, true, real.Result >= 0 ? "year.house_extra" : "year.house_credit"));
        }
        else if (h.Early is { } early)
        {
            sub = new T("year.house_early");
            if (early.Plan is > 0) rows.Add(new Line("", [De.Eur(early.Plan.Value)], "year.house_plan_note", NameKey: "year.house_plan"));
            if (early.Fee is > 0) rows.Add(new Line("", [De.Eur(early.Paid ?? 0)], "year.house_fee_note", [W("fee", feeLine(early.Fee.Value))], NameKey: "year.house_you_pay"));
        }
        else
        {
            var f = h.Forecast!;
            sub = new Say("year.house_est", W("rateYear", Y(f.RateYear)), W("date", De.Day(f.Since)));
            foreach (var l in f.Lines)
                rows.Add(l.N is { } n
                    ? new Line(l.Name, [De.Eur(l.Eur)], l.Guess ? "year.house_amount_guess" : "year.house_amount", [W("amount", De.Amount(n, l.Unit ?? "kWh"))])
                    : new Line(l.Name, [De.Eur(l.Eur)]));
            rows.Add(new Line("", [De.Eur(f.Total)], Sum: true, NameKey: "year.house_total"));
            rows.Add(h.Fee is > 0 ? new Line("", ["− " + De.Eur(f.Paid)], "year.house_fee_note", [W("fee", De.Eur(h.Fee.Value))], NameKey: "year.house_paid") : new Line("", ["− " + De.Eur(f.Paid)], NameKey: "year.house_paid"));
            rows.Add(new Line("", ["ca. " + De.Eur(De.Round10(f.Result))], "year.house_expected", [W("year", Y(h.Year + 1))], true, f.Result >= 0 ? "year.house_extra" : "year.house_credit"));
        }
        var parts = new List<IComponent> { new BlockTitle(new Say("year.house_title", W("year", Y(h.Year)))), Muted(sub) };
        if (rows.Count > 0) parts.Add(Lines.Of(rows, "year.col_item", "year.col_amount"));
        if (h.Forecast is { Missing: true }) parts.Add(new Notice("warn", new T("year.house_missing")));
        return new Card(null, [.. parts]) { Wide = true };
    }

    // ---- the plan year

    private static IEnumerable<IComponent> Preview(PreviewView p, YearView v)
    {
        var year = p.Year;
        var rows = new List<Line> { new("", [De.Eur(p.Preview.Paid)], p.Preview.Fee is not null ? "year.preview_fee_note" : null, p.Preview.Fee is { } f ? [W("fee", De.Eur(f))] : null, NameKey: "year.preview_fee") };
        if (p.Electricity is { } e)
            rows.Add(new Line("", ["ca. " + De.Eur(De.Round10(e))], "year.preview_power_note",
                [W("month", De.Eur(Math.Floor(e / 12 + 0.5m))), W("kwh", De.Num(p.Kwh ?? 0)), W("price", De.Num(p.PowerPrice * 100, 1))], NameKey: "year.preview_power"));
        foreach (var i in p.Bills)
            rows.Add(new Line("", [i.Estimate ? "ca. " + De.Eur(De.Round10(i.Amount ?? 0)) : De.Eur(Math.Abs(i.Amount ?? 0), 2)], i.Due is not null ? "year.preview_on" : "year.preview_expected",
                i.Due is { } d ? [W("date", De.Day(d))] : [W("year", Y(year))], NameKey: i.Amount < 0 ? "year.preview_credit" : "year.preview_extra", NameWords: [W("year", Y(i.Year))]));
        rows.Add(new Line("", ["ca. " + De.Eur(De.Round10(p.Total))], "year.preview_month", [W("month", De.Eur(Math.Floor(p.Total / 12 + 0.5m)))], true, "year.together"));
        yield return new Card(null, new BlockTitle(new Say("year.preview_title", W("year", Y(year)))), Lines.Of(rows, "year.col_item", "year.col_amount")) { Wide = true };
        var pv = p.Preview;
        if (pv.Plan is null && pv.Own is null) yield break;
        decimal? Plan(string name) => pv.Lines.FirstOrDefault(l => l.Name == name)?.Eur;
        var names = pv.Lines.Count == 3 ? pv.Lines.Select(l => l.Name).ToList() : null;
        string Cell(decimal? x) => x is { } n ? De.Eur(n) : "–";
        string Diff(decimal? x) => x is { } n ? (pv.Paid - n >= 0 ? "+ " : "− ") + De.Eur(Math.Abs(pv.Paid - n)) : "–";
        var mine = pv.Own is { } own ? new decimal?[] { own.Energy, own.House, own.Reserve } : [];
        string[] Cells(decimal? a, decimal? b) => pv.Own is null ? [Cell(a)] : [Cell(a), Cell(b)];
        var plan = new List<Line>();
        for (var i = 0; i < 3; i++)
            plan.Add(names is null ? new Line("", Cells(null, mine.Length > i ? mine[i] : null), NameKey: "year.plan_line_" + i) : new Line(names[i], Cells(Plan(names[i]), mine.Length > i ? mine[i] : null)));
        plan.Add(new Line("", Cells(pv.Plan, pv.Own?.Total), Sum: true, NameKey: "year.plan_total"));
        plan.Add(new Line("", Cells(pv.Paid, pv.Paid), NameKey: "year.house_you_pay"));
        plan.Add(new Line("", pv.Own is null ? [Diff(pv.Plan)] : [Diff(pv.Plan), Diff(pv.Own.Total)], Sum: true, NameKey: "year.plan_left"));
        var heads = pv.Own is null ? new[] { "year.col_item", "year.col_plan" } : ["year.col_item", "year.col_plan", "year.col_own"];
        yield return new Card(null, new BlockTitle(new Say("year.plan_title", W("year", Y(year)))), Lines.Of(plan, heads),
            Muted(new El(Tag.Span, new Say("year.plan_note", W("year", Y(year + 1))), new Text(" "), pv.Own is { } own2 ? new Say("year.plan_own", W("before", Y(year - 1)), W("rateYear", Y(own2.RateYear))) : (IComponent)new Text("")))) { Wide = true };
    }

    // ---- "Zählerstände und Kontrolle"

    private static IComponent Details(DetailsView d, YearView v)
    {
        var parts = new List<IComponent>();
        parts.Add(Lines.Of([.. d.Last.Select(l => new Line(l.Meter.Name, l.Last is { } r ? [De.Reading(r.V, l.Meter.Unit), De.Day(r.T)] : ["–", "–"]))], "year.col_meter", "year.col_reading", "year.col_taken"));
        if (d.Guess is { } g) parts.Add(Muted(new Say("year.details_guess", W("kwh", De.Num(g.Value)), W("date", De.Day(g.Since)))));
        if (d.BaseFeePerMonth is { } fee) parts.Add(Muted(new Say("year.details_base_fee", W("year", Y(v.Year)), W("fee", De.Eur(fee, 2)))));
        if (d.Check.Count > 0)
        {
            parts.Add(new BlockTitle(new Say("year.check_title", W("year", Y(v.Year)))));
            parts.Add(Lines.Of([.. d.Check.Select(i => new Line(De.Short(i.From) + " – " + De.Short(i.To), [De.Num(i.Meter), De.Num(i.Seen), De.Num(i.Rest)]))], "year.col_period", "year.col_meter_kwh", "year.col_seen", "year.col_rest"));
            parts.Add(Muted(new T("year.check_note")));
        }
        return new FoldCard("year.details_title", [.. parts]);
    }
}
