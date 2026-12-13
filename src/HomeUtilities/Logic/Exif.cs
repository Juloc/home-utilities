using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;

namespace HomeUtilities.Logic;

/// <summary>Ports <c>exifDate</c> of <c>www/calc.js</c> (ha-zaehler): when a JPEG was taken, read from its Exif data. Pure, no I/O.</summary>
public static partial class Exif
{
    [GeneratedRegex(@"^([0-9]{4}):([0-9]{2}):([0-9]{2}) ([0-9]{2}):([0-9]{2})")]
    private static partial Regex Stamp();

    /// <summary>The local date and time the photo says, <c>YYYY-MM-DDTHH:mm</c> (no zone), or null when it says none, the year is 2000 or before, or the bytes are not a JPEG with Exif.</summary>
    public static string? Date(ReadOnlySpan<byte> jpeg)
    {
        try
        {
            if (BinaryPrimitives.ReadUInt16BigEndian(jpeg) != 0xffd8) return null;
            var at = 2;
            var found = false;
            while (at + 4 <= jpeg.Length)
            {
                var marker = BinaryPrimitives.ReadUInt16BigEndian(jpeg[at..]);
                if (marker == 0xffe1 && BinaryPrimitives.ReadUInt32BigEndian(jpeg[(at + 4)..]) == 0x45786966) { found = true; break; }
                if (marker == 0xffda || (marker & 0xff00) != 0xff00) return null;
                at += 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg[(at + 2)..]);
            }
            if (!found) return null;
            var tiff = at + 10;
            var little = BinaryPrimitives.ReadUInt16BigEndian(jpeg[tiff..]) == 0x4949;
            var first = U32(jpeg, tiff, little, 4);
            var exif = Find(jpeg, tiff, little, first, 0x8769);
            var entry = (exif is { } e ? Find(jpeg, tiff, little, U32(jpeg, tiff, little, e + 8), 0x9003) : null) ?? Find(jpeg, tiff, little, first, 0x0132);
            if (entry is not { } at2) return null;
            var start = tiff + U32(jpeg, tiff, little, at2 + 8);
            var text = System.Text.Encoding.Latin1.GetString(jpeg.Slice(start, 19));
            var m = Stamp().Match(text);
            // A stamp that is no date ("2024:99:99 99:99") is none; the JavaScript would pass it on. A deliberate difference (docs/DECISIONS.md).
            return m.Success && string.CompareOrdinal(m.Groups[1].Value, "2000") > 0
                && DateTime.TryParseExact(m.Value, "yyyy:MM:dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                ? $"{m.Groups[1].Value}-{m.Groups[2].Value}-{m.Groups[3].Value}T{m.Groups[4].Value}:{m.Groups[5].Value}"
                : null;
        }
        catch (ArgumentOutOfRangeException) { return null; }
        catch (OverflowException) { return null; }
    }

    private static int U16(ReadOnlySpan<byte> b, int tiff, bool little, int o) =>
        little ? BinaryPrimitives.ReadUInt16LittleEndian(b[(tiff + o)..]) : BinaryPrimitives.ReadUInt16BigEndian(b[(tiff + o)..]);

    private static int U32(ReadOnlySpan<byte> b, int tiff, bool little, int o) =>
        checked((int)(little ? BinaryPrimitives.ReadUInt32LittleEndian(b[(tiff + o)..]) : BinaryPrimitives.ReadUInt32BigEndian(b[(tiff + o)..])));   // checked: an offset beyond int is a bad file, caught in Date

    private static int? Find(ReadOnlySpan<byte> b, int tiff, bool little, int dir, int tag)
    {
        var count = U16(b, tiff, little, dir);
        for (var i = 0; i < count; i++)
            if (U16(b, tiff, little, dir + 2 + i * 12) == tag) return dir + 2 + i * 12;
        return null;
    }
}
