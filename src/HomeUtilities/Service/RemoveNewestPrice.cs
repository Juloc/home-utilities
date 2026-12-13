using Base.Accounts;
using Base.Core;
using Base.Service;
using HomeUtilities.Logic;

namespace HomeUtilities.Service;

public sealed record PriceList(string Meter, string List);

/// <summary>Removes the newest price of a list (<see cref="ConfigEdit.RemoveNewestPrice"/>); the old doc stays in the history.</summary>
[NoTool("the owner edits the prices on the page")]
public sealed class RemoveNewestPrice(IHomeStore store) : Service<PriceList, None>
{
    public override ServiceInfo Info => new(Op.Execute, BasePermissions.Settings) { Danger = Danger.Dangerous };

    protected override async ValueTask<Result<None>> Run(Call<PriceList> c)
    {
        var done = await PriceSave.ApplyAsync(store, c.UserId, doc => ConfigEdit.RemoveNewestPrice(doc, c.In.Meter, c.In.List), c.Ct);
        if (!done.Ok) return done.Error!;
        c.Wrote();
        return new None();
    }
}
