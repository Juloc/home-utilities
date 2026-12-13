using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace HomeUtilities.Logic;

/// <summary>Ports <c>validate</c> of <c>www/calc.js</c>: what is wrong with a config before it is written. An empty list means fine. The messages are those of the JavaScript.</summary>
public static partial class ConfigCheck
{
    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2}")]
    private static partial Regex DatePrefix();

    [GeneratedRegex(@"^20[0-9]{2}\z")]
    private static partial Regex YearKey();

    private static bool IsDate(JsonNode? v) => J.Str(v) is { } s && DatePrefix().IsMatch(s) && JsTime.TryParse(s, out _);

    public static List<string> Validate(JsonNode? config)
    {
        var errors = new List<string>();
        foreach (var m in Meters.All)
        {
            var p = J.Get(config, "prices", m.Id);
            if (J.Arr(J.Get(p, "unit")) is not { Count: > 0 }) { errors.Add($"prices.{m.Id}.unit is missing"); continue; }
            foreach (var key in new[] { "unit", "day" })
            {
                var list = J.Items(J.Get(p, key)).ToList();
                if (!list.All(x => x is JsonArray && IsDate(J.At(x, 0)) && J.IsNum(J.At(x, 1)) && J.Num(J.At(x, 1)) >= 0)) errors.Add($"prices.{m.Id}.{key}: entries are [date, euro]");
                else if (list.Where((x, i) => i > 0 && JsTime.Parse(J.Str(x![0])!) <= JsTime.Parse(J.Str(list[i - 1]![0])!)).Any()) errors.Add($"prices.{m.Id}.{key}: dates must rise");
                else if (list.Any(x => J.Num(x![1]) > 100)) errors.Add($"prices.{m.Id}.{key}: price above 100 euro, cents entered?");
            }
        }
        if (J.Has(config, "firstFullYear") && !J.IsNum(J.Get(config, "firstFullYear"))) errors.Add("firstFullYear: year as a number");
        var ids = Meters.All.Select(m => m.Id).ToList();
        foreach (var a in J.Items(J.Get(config, "average", "items")))
        {
            var meters = J.Arr(J.Get(a, "meters"));
            var ok = J.Str(J.Get(a, "name")) is not null && meters is { Count: > 0 } && meters.All(x => J.Str(x) is { } id && ids.Contains(id)) && J.Num(J.Get(a, "perYear")) is > 0;
            if (!ok) errors.Add("average.items: name, meters, perYear");
        }
        foreach (var item in J.Items(J.Get(config, "solar", "items")))
            if (!(J.Str(J.At(item, 0)) is not null && J.IsNum(J.At(item, 1)))) errors.Add("solar.items: [name, euro]");
        if (J.Has(J.Get(config, "solar"), "since") && !IsDate(J.Get(config, "solar", "since"))) errors.Add("solar.since: date YYYY-MM-DD");
        var power = J.Get(config, "power");
        if (J.Id(J.Get(power, "sensorSince")) is not null && (!IsDate(J.Get(power, "sensorSince")) || J.Id(J.Get(power, "import")) is null)) errors.Add("power: sensorSince needs a date and an import statistic");
        if (J.Get(config, "house", "years") is JsonObject years)
            foreach (var (year, e) in years)
            {
                if (!YearKey().IsMatch(year)) errors.Add($"house.years.{year}: not a year");
                foreach (var k in new[] { "fee", "paid", "result", "plan", "house", "reserve" })
                    if (J.Has(e, k) && !J.IsNum(J.Get(e, k))) errors.Add($"house.years.{year}.{k}: number");
                if (J.Has(e, "due") && !IsDate(J.Get(e, "due"))) errors.Add($"house.years.{year}.due: date YYYY-MM-DD");
                if (J.Get(e, "read") is { } read && !(IsDate(J.Get(read, "date")) && Meters.All.Where(m => m.Id != "strom").All(m => J.IsNum(J.Get(read, m.Id))))) errors.Add($"house.years.{year}.read: date and all water and heat meters");
                if (J.Get(e, "bill") is { } bill && !(new[] { "heat", "warm", "water" }.All(k => J.IsNum(J.Get(bill, "price", k)) && J.IsNum(J.Get(bill, "fixed", k))) && J.IsNum(J.Get(bill, "house")) && J.IsNum(J.Get(bill, "reserve"))))
                    errors.Add($"house.years.{year}.bill: price, fixed, house, reserve");
                if (J.Get(e, "lines") is JsonArray lines && !lines.All(l => J.Str(J.At(l, 0)) is not null && J.IsNum(J.At(l, 1)))) errors.Add($"house.years.{year}.lines: [name, euro]");
            }
        return errors;
    }
}
