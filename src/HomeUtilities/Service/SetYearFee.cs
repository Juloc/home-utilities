using System.Globalization;
using Base.Accounts;
using Base.Core;
using Base.Service;
using HomeUtilities.Logic;

namespace HomeUtilities.Service;

/// <param name="Year">The year, four digits.</param>
/// <param name="Fee">The monthly fee as typed: comma or point.</param>
public sealed record NewFee(string Year, string Fee);

/// <summary>Sets the monthly house fee of a year (<see cref="ConfigEdit.SetFee"/>). Every wrong field is named at once (FORM-02).</summary>
[NoTool("the owner edits the prices on the page")]
public sealed class SetYearFee(IHomeStore store) : Service<NewFee, None>
{
    public override ServiceInfo Info => new(Op.Execute, BasePermissions.Settings);

    private static int? YearOf(string? text) => int.TryParse((text ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var y) && y is >= 2000 and <= 2099 ? y : null;

    protected override Error? Validate(NewFee input)
    {
        var v = new Validator();
        if (string.IsNullOrWhiteSpace(input.Year)) v.Fail("year", Validator.Required);
        else if (YearOf(input.Year) is null) v.Fail("year", Validator.NotValid);
        if (string.IsNullOrWhiteSpace(input.Fee)) v.Fail("fee", Validator.Required);
        else if (Checks.ParseValue(input.Fee) is not { } x) v.Fail("fee", Validator.NotValid);
        else if (x < 0 || x > ConfigEdit.MaxFee) v.Fail("fee", Validator.OutOfRange);
        else if (ConfigEdit.Decimals(x) > ConfigEdit.MaxDecimals) v.Fail("fee", "too_precise");
        return v.Error;
    }

    protected override async ValueTask<Result<None>> Run(Call<NewFee> c)
    {
        var year = YearOf(c.In.Year)!.Value;
        var fee = Checks.ParseValue(c.In.Fee)!.Value;
        var done = await PriceSave.ApplyAsync(store, c.UserId, doc => ConfigEdit.SetFee(doc, year, fee), c.Ct);
        if (!done.Ok) return done.Error!;
        c.Wrote();
        return new None();
    }
}
