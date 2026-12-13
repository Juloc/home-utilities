using HomeUtilities.Service;

namespace HomeUtilities.Tests;

public class MeterReaderTests
{
    [Fact]
    public async Task Until_the_base_can_send_images_the_reader_answers_unsupported_input()
    {
        var r = await new MeterReader().ReadAsync(Guid.NewGuid(), [0xff, 0xd8], "image/jpeg", CancellationToken.None);
        Assert.False(r.Ok);
        Assert.Equal("ai_unsupported_input", r.Error!.Code);
    }
}
