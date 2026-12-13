using System.Net;
using System.Text.Json.Nodes;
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

    private const string PricesAddress = "/einstellungen/preise";
    private const string RemoveAddress = "/einstellungen/preise/entfernen";

    private static int Count(JsonNode? config, string meter, string list) => ((JsonArray)config!["prices"]![meter]![list]!).Count;

    private static async Task<(AppKit Kit, string Token, IHomeStore Store, Guid Admin)> StartWithConfigAsync(JsonNode? config = null)
    {
        var kit = await AppKit.StartAsync();
        var admin = await kit.AddPersonAsync("Test Admin", "admin");
        var store = kit.App.Services.GetRequiredService<IHomeStore>();
        await store.SaveConfigAsync(config ?? GoldenFile.Config, admin.Id);
        return (kit, admin.Token, store, admin.Id);
    }

    [Fact]
    public async Task Removing_the_only_unit_price_shows_the_dialog_again_with_the_reason_and_answers_422()
    {
        var (kit, token, store, _) = await StartWithConfigAsync();
        await using var disposeKit = kit;
        var url = RemoveAddress + "?meter=keller&list=unit";
        var answer = await kit.PostAsync(url, token, [new("meter", "keller"), new("list", "unit"), new("from", "2024-01-01")], url);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, answer.StatusCode);
        var body = await answer.Content.ReadAsStringAsync();
        Assert.True(body.Contains("Der einzige Preis je Einheit bleibt") || body.Contains("The only price per unit stays"), "the reason is shown");   // err.last_price
        Assert.Equal(1, Count(await store.ConfigAsync(), "keller", "unit"));
    }

    [Fact]
    public async Task A_removal_that_names_a_price_that_is_no_longer_the_newest_removes_nothing()
    {
        var (kit, token, store, adminId) = await StartWithConfigAsync();
        await using var disposeKit = kit;
        var url = RemoveAddress + "?meter=strom&list=unit";
        await store.SaveConfigAsync(ConfigEdit.AddPrice(GoldenFile.Config, "strom", "unit", "2027-01-01", 0.36m).Doc!, adminId);
        Assert.Equal(3, Count(await store.ConfigAsync(), "strom", "unit"));

        // the question was about 2026-01-01, which is no longer the newest
        var stale = await kit.PostAsync(url, token, [new("meter", "strom"), new("list", "unit"), new("from", "2026-01-01")], url);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, stale.StatusCode);
        Assert.Equal(3, Count(await store.ConfigAsync(), "strom", "unit"));

        // the one that is shown now goes
        var fresh = await kit.PostAsync(url, token, [new("meter", "strom"), new("list", "unit"), new("from", "2027-01-01")], url);
        Assert.Equal(HttpStatusCode.SeeOther, fresh.StatusCode);
        Assert.Equal(2, Count(await store.ConfigAsync(), "strom", "unit"));
    }

    [Fact]
    public async Task A_price_that_would_make_the_config_invalid_answers_422_and_keeps_what_was_typed()
    {
        var broken = GoldenFile.Config;
        broken["house"]!["years"]!["2026"] = JsonNode.Parse("""{"bill":{}}""");     // already wrong elsewhere: every edit fails the check as a whole
        var (kit, token, store, _) = await StartWithConfigAsync(broken);
        await using var disposeKit = kit;
        var answer = await kit.PostAsync(PricesAddress + "?do=add", token, [new("meter", "strom"), new("list", "unit"), new("from", "2027-01-01"), new("value", "0,36")], PricesAddress);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, answer.StatusCode);
        var body = await answer.Content.ReadAsStringAsync();
        Assert.Contains("value=\"0,36\"", body);
        Assert.Equal(2, Count(await store.ConfigAsync(), "strom", "unit"));
    }

    [Fact]
    public async Task A_failed_add_does_not_empty_the_fee_form()
    {
        var (kit, token, _, _) = await StartWithConfigAsync();
        await using var disposeKit = kit;
        var answer = await kit.PostAsync(PricesAddress + "?do=add", token, [new("meter", "strom"), new("list", "unit"), new("from", "2027-01-01"), new("value", "abc")], PricesAddress);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, answer.StatusCode);
        var body = await answer.Content.ReadAsStringAsync();
        var year = System.Text.RegularExpressions.Regex.Match(body, "<input[^>]*name=\"year\"[^>]*>").Value;
        Assert.Contains($"value=\"{DateTime.UtcNow.Year}\"", year);
    }

    [Fact]
    public async Task A_price_with_five_decimals_is_shown_in_full_and_seven_decimals_are_refused()
    {
        var (kit, token, store, adminId) = await StartWithConfigAsync();
        await using var disposeKit = kit;
        var added = await PriceSave.ApplyAsync(store, adminId, doc => ConfigEdit.AddPrice(doc, "strom", "unit", "2027-01-01", 0.31845m), default);
        Assert.True(added.Ok);
        var page = await (await kit.Client.SendAsync(kit.Get(PricesAddress, token))).Content.ReadAsStringAsync();
        Assert.True(page.Contains("0,31845") || page.Contains("0.31845"), "the price is shown with all its decimals");

        var refused = await kit.PostAsync(PricesAddress + "?do=add", token, [new("meter", "strom"), new("list", "unit"), new("from", "2028-01-01"), new("value", "0,1234567")], PricesAddress);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal(3, Count(await store.ConfigAsync(), "strom", "unit"));
    }

    [Fact]
    public async Task The_table_shows_the_date_in_words_and_the_remove_question_names_the_kind_of_price()
    {
        var (kit, token, _, _) = await StartWithConfigAsync();
        await using var disposeKit = kit;
        var page = await (await kit.Client.SendAsync(kit.Get(PricesAddress, token))).Content.ReadAsStringAsync();
        Assert.Contains("<time datetime=\"2026-01-01\"", page);       // base's date writer, not the raw text
        var question = await (await kit.Client.SendAsync(kit.Get(RemoveAddress + "?meter=strom&list=day", token))).Content.ReadAsStringAsync();
        Assert.True(question.Contains("Preis je Tag") || question.Contains("Price per day"), "the question says which list");
    }
}
