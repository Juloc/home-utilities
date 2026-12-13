using System.Net;
using HomeUtilities.Logic;
using HomeUtilities.Service;
using Microsoft.Extensions.DependencyInjection;

namespace HomeUtilities.Tests;

/// <summary>Plan 2c: who may open the prices page, and what saving does to the stored config (a real database, TEST-01).</summary>
public class PricesPageTests
{
    [Fact]
    public async Task A_member_without_base_settings_is_refused_and_an_administrator_sees_the_page()
    {
        await using var kit = await AppKit.StartAsync();
        var member = await kit.AddPersonAsync("Test Member", "member");
        var admin = await kit.AddPersonAsync("Test Admin", "admin");

        var refused = await kit.Client.SendAsync(kit.Get("/einstellungen/preise", member.Token));
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        var refusedRemove = await kit.Client.SendAsync(kit.Get("/einstellungen/preise/entfernen?meter=strom&list=unit", member.Token));
        Assert.Equal(HttpStatusCode.Forbidden, refusedRemove.StatusCode);

        var shown = await kit.Client.SendAsync(kit.Get("/einstellungen/preise", admin.Token));
        Assert.Equal(HttpStatusCode.OK, shown.StatusCode);
        Assert.Contains("/import", await shown.Content.ReadAsStringAsync());      // no config yet: a sentence and the way to the import
    }

    [Fact]
    public async Task A_price_is_saved_into_the_config_and_a_change_that_would_break_it_is_refused()
    {
        await using var kit = await AppKit.StartAsync();
        var admin = await kit.AddPersonAsync("Test Admin", "admin");
        var store = kit.App.Services.GetRequiredService<IHomeStore>();

        var none = await PriceSave.ApplyAsync(store, admin.Id, doc => ConfigEdit.SetFee(doc, 2026, 300m), default);
        Assert.Equal("no_config", none.Error!.Code);

        await store.SaveConfigAsync(GoldenFile.Config, admin.Id);
        var added = await PriceSave.ApplyAsync(store, admin.Id, doc => ConfigEdit.AddPrice(doc, "strom", "unit", "2027-01-01", 0.36m), default);
        Assert.True(added.Ok);
        Assert.Equal(3, ((System.Text.Json.Nodes.JsonArray)(await store.ConfigAsync())!["prices"]!["strom"]!["unit"]!).Count);

        var late = await PriceSave.ApplyAsync(store, admin.Id, doc => ConfigEdit.AddPrice(doc, "strom", "unit", "2026-06-01", 0.4m), default);
        Assert.Equal("date_too_early", late.Error!.Fields!["from"]);
        Assert.Equal(3, ((System.Text.Json.Nodes.JsonArray)(await store.ConfigAsync())!["prices"]!["strom"]!["unit"]!).Count);
    }
}
