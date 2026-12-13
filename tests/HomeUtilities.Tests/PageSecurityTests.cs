using System.Net;
using System.Reflection;
using Base.Ui;
using HomeUtilities.ReadPages;
using HomeUtilities.Yearly;

namespace HomeUtilities.Tests;

/// <summary>Who may open the year page and the reading page (SEC-03): the permissions the pages name, the table of roles, and a person with no right at the door.</summary>
public class PageSecurityTests
{
    private static string Permission(Type page) => page.GetCustomAttribute<PageAttribute>()!.Permission;

    [Fact]
    public void The_year_page_needs_readings_read_and_the_reading_pages_need_readings_write()
    {
        Assert.Equal("readings.read", Permission(typeof(YearPage)));
        Assert.Equal("readings.write", Permission(typeof(ReadPage)));
        Assert.Equal("readings.write", Permission(typeof(ReadDeletePage)));
    }

    [Fact]
    public void A_member_holds_both_rights_and_the_places_of_the_menu_name_them()
    {
        var member = HomeUtilitiesHost.Options.Roles.Single(r => r.Key == "member");
        Assert.Contains("readings.read", member.Permissions!);
        Assert.Contains("readings.write", member.Permissions!);
        var places = HomeUtilitiesHost.Options.Places!;
        Assert.Equal("readings.read", places.Single(p => p.Path == "/").Permission);
        Assert.Equal("readings.write", places.Single(p => p.Path == "/ablesen").Permission);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/ablesen")]
    [InlineData("/ablesen/strom/delete")]
    public async Task A_person_with_a_role_that_holds_no_right_is_refused(string path)
    {
        await using var kit = await AppKit.StartAsync();
        var nobody = await kit.AddPersonAsync("Test Nobody", "viewer");
        var response = await kit.Client.SendAsync(kit.Get(path, nobody.Token));
        Assert.True(response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"{path}: {response.StatusCode}");
        Assert.DoesNotContain("Zählerstand", await response.Content.ReadAsStringAsync());
    }
}
