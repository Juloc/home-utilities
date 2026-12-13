using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace HomeUtilities.Logic;

/// <summary>What an edit of the config gives: the new doc, or a stable code (<see cref="ConfigEdit.Codes"/>). Never both.</summary>
public sealed record EditResult(JsonNode? Doc, string? Code)
{
    public bool Ok => Doc is not null;
}

/// <summary>
/// Edits of the settings doc that the prices page offers (CLAUDE.md: Logic, pure, no I/O). Each method works on a deep clone and returns it, or a code; the input doc is never changed.
/// The caller still runs <see cref="ConfigCheck.Validate"/> on the result before saving it.
/// </summary>
public static partial class ConfigEdit
{
    /// <summary>The codes an edit answers with. A code without a field has a text <c>err.&lt;code&gt;</c>; one that belongs to a field (date, date too early, value, year) is shown at that field (<c>form.error.*</c>, see PriceSave.Failure).</summary>
    public static class Codes
    {
        public const string Meter = "meter_unknown", List = "list_unknown", Date = "date_invalid", DateTooEarly = "date_too_early", Value = "value_invalid", Empty = "list_empty", LastPrice = "last_price", PriceChanged = "price_changed", Year = "year_invalid", NoConfig = "no_config";
    }

    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2}\z")]
    private static partial Regex DateText();

    /// <summary>The most a price per unit or per day may be: ConfigCheck refuses more ("cents entered?").</summary>
    public const decimal MaxPrice = 100m;

    /// <summary>The most a monthly fee may be.</summary>
    public const decimal MaxFee = 10000m;

    private static EditResult Fail(string code) => new(null, code);

    private static decimal Tidy(decimal v) => v / 1.0000000000000000000000000000m;

    /// <summary>The most decimals a price or fee may have; more is refused at the field, so what is saved is what can be shown.</summary>
    public const int MaxDecimals = 6;

    /// <summary>How many decimals the value has without trailing zeros (0.31845 is 5, 0.360 is 2).</summary>
    public static int Decimals(decimal v) => (decimal.GetBits(Tidy(v))[3] >> 16) & 0xFF;

    private static JsonArray? Prices(JsonNode doc, string meter, string list, bool create)
    {
        if (doc is not JsonObject root) return null;
        if (J.Get(root, "prices", meter) is not JsonObject m) return null;
        if (m[list] is JsonArray a) return a;
        if (!create) return null;
        var made = new JsonArray();
        m[list] = made;
        return made;
    }

    private static bool KnownMeter(string meter) => Meters.All.Any(m => m.Id == meter);

    /// <summary>Adds the price <paramref name="value"/> from <paramref name="from"/> (yyyy-MM-dd) to the end of the list; the date must be after the newest entry.</summary>
    public static EditResult AddPrice(JsonNode doc, string meter, string list, string from, decimal value)
    {
        if (!KnownMeter(meter)) return Fail(Codes.Meter);
        if (list is not ("unit" or "day")) return Fail(Codes.List);
        from = (from ?? "").Trim();
        if (!DateText().IsMatch(from) || !JsTime.TryParse(from, out var fromMs)) return Fail(Codes.Date);
        if (value <= 0 || value > MaxPrice) return Fail(Codes.Value);
        var copy = doc.DeepClone();
        var items = Prices(copy, meter, list, create: true);
        if (items is null) return Fail(Codes.Meter);
        if (items.Count > 0 && J.Str(J.At(items[^1], 0)) is { } newest && JsTime.TryParse(newest, out var newestMs) && fromMs <= newestMs) return Fail(Codes.DateTooEarly);
        items.Add(new JsonArray(JsonValue.Create(from), JsonValue.Create(Tidy(value))));
        return new EditResult(copy, null);
    }

    /// <summary>
    /// Removes the newest entry of the list, but only when its date is <paramref name="from"/>, the one the person was asked about: a resend or a second tab after the newest has changed gets <see cref="Codes.PriceChanged"/> and removes nothing.
    /// An empty list has none; the only entry of a unit list stays (a meter needs a price).
    /// </summary>
    public static EditResult RemoveNewestPrice(JsonNode doc, string meter, string list, string from)
    {
        if (!KnownMeter(meter)) return Fail(Codes.Meter);
        if (list is not ("unit" or "day")) return Fail(Codes.List);
        var copy = doc.DeepClone();
        var items = Prices(copy, meter, list, create: false);
        if (items is null || items.Count == 0) return Fail(Codes.Empty);
        if (list == "unit" && items.Count == 1) return Fail(Codes.LastPrice);
        if (J.Str(J.At(items[^1], 0)) != (from ?? "").Trim()) return Fail(Codes.PriceChanged);
        items.RemoveAt(items.Count - 1);
        return new EditResult(copy, null);
    }

    /// <summary>Sets the monthly fee of a year (20xx); a year that is not in the config yet is added at the end.</summary>
    public static EditResult SetFee(JsonNode doc, int year, decimal fee)
    {
        if (year is < 2000 or > 2099) return Fail(Codes.Year);
        if (fee < 0 || fee > MaxFee) return Fail(Codes.Value);
        if (doc is not JsonObject) return Fail(Codes.NoConfig);
        var copy = (JsonObject)doc.DeepClone();
        if (copy["house"] is not JsonObject house) copy["house"] = house = new JsonObject();
        if (house["years"] is not JsonObject years) house["years"] = years = new JsonObject();
        var key = year.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (years[key] is not JsonObject entry) years[key] = entry = new JsonObject();
        entry["fee"] = JsonValue.Create(Tidy(fee));
        return new EditResult(copy, null);
    }
}
