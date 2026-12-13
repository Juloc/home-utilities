using Base.Accounts;
using Base.Core;
using Base.Service;
using HomeUtilities.Logic;

namespace HomeUtilities.Service;

/// <param name="From">The date of the newest price as it was shown in the question; the removal happens only while it is still the newest.</param>
public sealed record PriceList(string Meter, string List, string From);

/// <summary>Removes the newest price of a list (<see cref="ConfigEdit.RemoveNewestPrice"/>); the old doc stays in the history.</summary>
[NoTool("the owner edits the prices on the page")]
public sealed class RemoveNewestPrice(IHomeStore store) : Service<PriceList, None>
{
    public override ServiceInfo Info => new(Op.Execute, BasePermissions.Settings) { Danger = Danger.Dangerous };

    protected override async ValueTask<Result<None>> Run(Call<PriceList> c)
    {
        var done = await PriceSave.ApplyAsync(store, c.UserId, doc => ConfigEdit.RemoveNewestPrice(doc, c.In.Meter, c.In.List, c.In.From), c.Ct);
        if (!done.Ok) return done.Error!;
        c.Wrote();
        return new None();
    }
}
