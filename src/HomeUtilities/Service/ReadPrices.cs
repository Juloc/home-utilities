using Base.Accounts;
using Base.Core;
using Base.Service;
using HomeUtilities.Logic;

namespace HomeUtilities.Service;

public sealed record PriceLine(string From, decimal Value);

/// <summary>The prices of one meter: per unit and per day (the base fee), oldest first.</summary>
public sealed record MeterPrices(string MeterId, string Name, string Unit, IReadOnlyList<PriceLine> UnitPrices, IReadOnlyList<PriceLine> DayPrices);

/// <summary>The monthly fee of a year, or null while the year has none.</summary>
public sealed record YearFee(int Year, decimal? Fee);

/// <summary>What the prices page shows. <see cref="HasConfig"/> is false before the first import.</summary>
public sealed record PricesView(bool HasConfig, IReadOnlyList<MeterPrices> Meters, IReadOnlyList<YearFee> Years);

/// <summary>Reads the prices and the monthly fees out of the settings doc. Only the owner of the settings sees them.</summary>
[NoTool("the owner edits the prices on the page")]
public sealed class ReadPrices(IHomeStore store) : Service<None, PricesView>
{
    public override ServiceInfo Info => new(Op.Read, BasePermissions.Settings);

    protected override async ValueTask<Result<PricesView>> Run(Call<None> c)
    {
        var config = await store.ConfigAsync(c.Ct);
        if (config is null) return new PricesView(false, [], []);
        static List<PriceLine> Lines(System.Text.Json.Nodes.JsonNode? list) =>
            [.. J.Items(list).Where(x => J.Str(J.At(x, 0)) is not null && J.IsNum(J.At(x, 1))).Select(x => new PriceLine(J.Str(J.At(x, 0))!, J.Num(J.At(x, 1))!.Value))];
        var meters = Meters.All.Select(m => new MeterPrices(m.Id, m.Name, m.Unit, Lines(J.Get(config, "prices", m.Id, "unit")), Lines(J.Get(config, "prices", m.Id, "day")))).ToList();
        var years = new List<YearFee>();
        if (J.Get(config, "house", "years") is System.Text.Json.Nodes.JsonObject o)
            foreach (var (key, entry) in o)
                if (int.TryParse(key, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var year)) years.Add(new YearFee(year, J.Num(J.Get(entry, "fee"))));
        years.Sort((a, b) => a.Year.CompareTo(b.Year));
        return new PricesView(true, meters, years);
    }
}
