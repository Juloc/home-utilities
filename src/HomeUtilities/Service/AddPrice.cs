using System.Globalization;
using Base.Accounts;
using Base.Core;
using Base.Service;
using HomeUtilities.Logic;

namespace HomeUtilities.Service;

/// <param name="Meter">The meter id.</param>
/// <param name="List"><c>unit</c> (euro per unit) or <c>day</c> (euro per day).</param>
/// <param name="From">The date it counts from, yyyy-MM-dd.</param>
/// <param name="Value">What the person typed: comma or point.</param>
public sealed record NewPrice(string Meter, string List, string From, string Value);

/// <summary>Adds a price from a date to the end of a list of the settings doc (<see cref="ConfigEdit.AddPrice"/>). Every wrong field is named at once (FORM-02).</summary>
[NoTool("the owner edits the prices on the page")]
public sealed class AddPrice(IHomeStore store) : Service<NewPrice, None>
{
    public override ServiceInfo Info => new(Op.Execute, BasePermissions.Settings);

    protected override Error? Validate(NewPrice input)
    {
        var v = new Validator();
        if (!Meters.All.Any(m => m.Id == input.Meter)) v.Fail("meter", Validator.NotValid);
        if (input.List is not ("unit" or "day")) v.Fail("list", Validator.NotValid);
        if (string.IsNullOrWhiteSpace(input.From)) v.Fail("from", Validator.Required);
        else if (!DateOnly.TryParseExact(input.From.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) v.Fail("from", Validator.NotValid);
        if (string.IsNullOrWhiteSpace(input.Value)) v.Fail("value", Validator.Required);
        else if (Checks.ParseValue(input.Value) is not { } x) v.Fail("value", Validator.NotValid);
        else if (x <= 0 || x > ConfigEdit.MaxPrice) v.Fail("value", Validator.OutOfRange);
        else if (ConfigEdit.Decimals(x) > ConfigEdit.MaxDecimals) v.Fail("value", "too_precise");
        return v.Error;
    }

    protected override async ValueTask<Result<None>> Run(Call<NewPrice> c)
    {
        var value = Checks.ParseValue(c.In.Value)!.Value;
        var done = await PriceSave.ApplyAsync(store, c.UserId, doc => ConfigEdit.AddPrice(doc, c.In.Meter, c.In.List, c.In.From, value), c.Ct);
        if (!done.Ok) return done.Error!;
        c.Wrote();
        return new None();
    }
}
