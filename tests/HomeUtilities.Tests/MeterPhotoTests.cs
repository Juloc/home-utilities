using HomeUtilities.Logic;

namespace HomeUtilities.Tests;

public class MeterPhotoTests
{
    [Fact]
    public void A_plain_answer_is_read()
    {
        var r = MeterPhoto.Parse("""{"stand":"123.456","zaehlernummer":"1234567890","art":"warm"}""");
        Assert.True(r.Ok);
        Assert.Equal(new MeterRead(123.456m, "1234567890", "warm"), r.Value);
    }

    [Fact]
    public void A_fenced_answer_is_read_and_comma_and_number_values_work()
    {
        var r = MeterPhoto.Parse("Hier:\n```json\n{\"stand\": \"1 234,5\", \"zaehlernummer\": 12345678, \"art\": \"Strom\"}\n```");
        Assert.True(r.Ok);
        Assert.Equal(new MeterRead(1234.5m, "12345678", "strom"), r.Value);
        var n = MeterPhoto.Parse("""{"stand": 77.25, "zaehlernummer": "", "art": ""}""");
        Assert.Equal(new MeterRead(77.25m, "", ""), n.Value);
    }

    [Fact]
    public void Empty_fields_give_a_read_without_value()
    {
        var r = MeterPhoto.Parse("""{"stand":"","zaehlernummer":"","art":""}""");
        Assert.True(r.Ok);
        Assert.Equal(new MeterRead(null, "", ""), r.Value);
        Assert.Equal(new MeterRead(null, "", ""), MeterPhoto.Parse("{}").Value);
        Assert.Null(MeterPhoto.Parse("""{"stand":"abc"}""").Value.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Ich kann das nicht lesen.")]
    [InlineData("{ not json }")]
    [InlineData("[1,2]")]
    public void Garbage_gives_photo_bad_answer(string? answer)
    {
        var r = MeterPhoto.Parse(answer);
        Assert.False(r.Ok);
        Assert.Equal("photo.bad_answer", r.Error!.Code);
    }

    [Fact]
    public void The_prompt_is_the_card_text_and_names_the_fields()
    {
        Assert.StartsWith("Das Foto zeigt einen Zaehler:", MeterPhoto.Prompt);
        Assert.EndsWith("sind NIE die Zaehlernummer.", MeterPhoto.Prompt);
        Assert.Contains("stand", MeterPhoto.Shape);
        Assert.Contains("zaehlernummer", MeterPhoto.Shape);
        Assert.Contains("art", MeterPhoto.Shape);
    }

    private static readonly (string, string)[] Known = [("keller", "123 456-7890"), ("strom", "A1")];

    [Fact]
    public void A_known_serial_wins_over_the_kind()
        => Assert.Equal("keller", MeterPhoto.Guess("1234567890", "warm", Known));

    [Theory]
    [InlineData("warm", "bad_warm")]
    [InlineData("kalt", "")]   // the bath and the cellar are both cold: no guess (M1)
    [InlineData("waerme", "waerme")]
    [InlineData("strom", "strom")]
    [InlineData("WARM", "bad_warm")]
    [InlineData("", "")]
    [InlineData("gas", "")]
    public void Without_a_known_serial_the_kind_decides(string kind, string meter)
        => Assert.Equal(meter, MeterPhoto.Guess("999", kind, Known));

    [Fact]
    public void An_empty_serial_never_matches()
        => Assert.Equal("", MeterPhoto.Guess("", "", [("keller", "")]));

    [Fact]
    public void A_repeated_field_does_not_throw_and_the_last_one_counts()
    {
        var r = MeterPhoto.Parse("""{"stand":"1.5","stand":"2.5","zaehlernummer":"1","art":"warm"}""");
        Assert.True(r.Ok);
        Assert.Equal(new MeterRead(2.5m, "1", "warm"), r.Value);
    }
}
