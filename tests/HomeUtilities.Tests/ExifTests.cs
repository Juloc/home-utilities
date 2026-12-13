using System.Text;
using HomeUtilities.Logic;

namespace HomeUtilities.Tests;

/// <summary>Exif.Date on made-up JPEG bytes built here (no real photo).</summary>
public class ExifTests
{
    // Builds SOI + APP1 "Exif" + TIFF. One IFD0; with `exifTag` the date sits in the Exif sub-IFD (tag 0x9003), else in IFD0 as 0x0132.
    private static byte[] Jpeg(string? stamp, bool little, bool inExifIfd = true, bool withApp0 = false)
    {
        var tiff = new List<byte>();
        void W16(int v) { if (little) { tiff.Add((byte)v); tiff.Add((byte)(v >> 8)); } else { tiff.Add((byte)(v >> 8)); tiff.Add((byte)v); } }
        void W32(int v) { if (little) { W16(v & 0xffff); W16(v >> 16); } else { W16(v >> 16); W16(v & 0xffff); } }
        tiff.AddRange(little ? "II"u8.ToArray() : "MM"u8.ToArray());
        W16(42); W32(8);
        var text = stamp is null ? [] : Encoding.ASCII.GetBytes(stamp + "\0");
        if (stamp is null) { W16(0); W32(0); }
        else if (inExifIfd)
        {
            W16(1); W16(0x8769); W16(4); W32(1); W32(26);   // IFD0 at 8: count 2 + 12 + next 4 -> exif IFD at 26
            W32(0);
            W16(1); W16(0x9003); W16(2); W32(20); W32(44);  // exif IFD at 26: 2 + 12 + 4 = 18 -> text at 44
            W32(0);
            tiff.AddRange(text);
        }
        else
        {
            W16(1); W16(0x0132); W16(2); W32(20); W32(26);  // IFD0 at 8: 2 + 12 + 4 = 18 -> text at 26
            W32(0);
            tiff.AddRange(text);
        }
        var app1 = new List<byte>(Encoding.ASCII.GetBytes("Exif\0\0"));
        app1.AddRange(tiff);
        var jpeg = new List<byte> { 0xff, 0xd8 };
        if (withApp0) jpeg.AddRange([0xff, 0xe0, 0x00, 0x04, 0x00, 0x00]);
        jpeg.AddRange([0xff, 0xe1, (byte)((app1.Count + 2) >> 8), (byte)(app1.Count + 2)]);
        jpeg.AddRange(app1);
        jpeg.AddRange([0xff, 0xd9]);
        return [.. jpeg];
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DateTimeOriginal_is_read_in_both_byte_orders(bool little)
        => Assert.Equal("2026-11-30T08:15", Exif.Date(Jpeg("2026:11:30 08:15:42", little)));

    [Fact]
    public void An_APP0_segment_before_the_Exif_one_is_skipped()
        => Assert.Equal("2026-11-30T08:15", Exif.Date(Jpeg("2026:11:30 08:15:42", true, withApp0: true)));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_DateTime_0x0132_is_used_when_there_is_no_original(bool little)
        => Assert.Equal("2025-02-03T04:05", Exif.Date(Jpeg("2025:02:03 04:05:06", little, inExifIfd: false)));

    [Fact]
    public void A_JPEG_without_a_date_gives_null()
        => Assert.Null(Exif.Date(Jpeg(null, true)));

    [Fact]
    public void A_JPEG_without_Exif_gives_null()
        => Assert.Null(Exif.Date([0xff, 0xd8, 0xff, 0xe0, 0x00, 0x04, 0x00, 0x00, 0xff, 0xda, 0x00, 0x02]));

    [Theory]
    [InlineData("2000:12:31 23:59:59")]
    [InlineData("1999:01:01 00:00:00")]
    public void A_year_up_to_2000_gives_null(string stamp)
        => Assert.Null(Exif.Date(Jpeg(stamp, true)));

    [Fact]
    public void The_year_2001_is_taken()
        => Assert.Equal("2001-01-01T00:00", Exif.Date(Jpeg("2001:01:01 00:00:00", false)));

    [Fact]
    public void A_text_that_is_no_date_gives_null()
        => Assert.Null(Exif.Date(Jpeg("not a date at all", true)));

    [Fact]
    public void Garbage_empty_and_cut_off_bytes_give_null()
    {
        Assert.Null(Exif.Date([]));
        Assert.Null(Exif.Date([1, 2, 3, 4, 5, 6, 7, 8]));
        Assert.Null(Exif.Date([0xff, 0xd8]));
        var cut = Jpeg("2026:11:30 08:15:42", true);
        Assert.Null(Exif.Date(cut.AsSpan(0, cut.Length - 25)));
        Assert.Null(Exif.Date(cut.AsSpan(0, 20)));
    }

    // ---- M5, M6, C6
    [Fact]
    public void An_IFD_offset_beyond_int_gives_null_not_a_wrong_read()
    {
        byte[] jpeg = [0xff, 0xd8, 0xff, 0xe1, 0x00, 0x10, 0x45, 0x78, 0x69, 0x66, 0x00, 0x00, 0x4d, 0x4d, 0x00, 0x2a, 0xff, 0xff, 0xff, 0xf8, 0xff, 0xd9];
        Assert.Null(Exif.Date(jpeg));
    }

    [Theory]
    [InlineData("2024:99:99 99:99:99")]
    [InlineData("2023:02:30 10:00:00")]
    [InlineData("2024:01:01 24:00:00")]
    public void A_stamp_that_is_no_date_gives_null(string stamp) => Assert.Null(Exif.Date(Jpeg(stamp, true)));
}
