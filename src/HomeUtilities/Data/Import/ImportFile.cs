using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Base.Core;
using HomeUtilities.Logic;

namespace HomeUtilities.Data.Import;

/// <summary>One point of a sensor or day row in the file: <c>[start, change]</c>, the start in milliseconds since 1970 (UTC).</summary>
[JsonConverter(typeof(PairConverter))]
public readonly record struct Pair(long Start, decimal Change);

/// <summary>Writes and reads <see cref="Pair"/> as the short array <c>[start, change]</c> (a year of hours would be far larger as objects).</summary>
public sealed class PairConverter : JsonConverter<Pair>
{
    public override Pair Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("a point is [start, change]");
        reader.Read();
        var start = reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var s) ? s : throw new JsonException("a point's start is a whole number of milliseconds");
        reader.Read();
        var change = reader.TokenType == JsonTokenType.Number && reader.TryGetDecimal(out var c) ? c : throw new JsonException("a point's change is a number");
        reader.Read();
        if (reader.TokenType != JsonTokenType.EndArray) throw new JsonException("a point is [start, change]");
        return new Pair(start, change);
    }

    public override void Write(Utf8JsonWriter writer, Pair value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        writer.WriteNumberValue(value.Start);
        writer.WriteNumberValue(value.Change);
        writer.WriteEndArray();
    }
}

/// <summary>A reading of the file. <see cref="T"/> is the instant as the cards write it (the same rules as <c>Date.parse</c>); after <see cref="ImportFile.Parse"/> it is the ISO instant in UTC.</summary>
public sealed record ImportReading(string T, decimal V, bool Neu = false, string? Serial = null)
{
    [JsonIgnore]
    public long Ms => JsTime.Parse(T);
}

/// <summary>
/// The export file (docs/IMPORT-FORMAT.md): what the Home Assistant side writes and /import reads. It checks itself: <see cref="Parse"/> refuses a file that is not this format with a code the page has a text for
/// (<c>import.err.&lt;code&gt;</c>) and a plain English line naming the place; nothing of the file's content is ever written to a log.
/// </summary>
public sealed class ImportFile
{
    public const string FormatName = "home-utilities-export";
    public const int CurrentVersion = 1;

    /// <summary>The most readings, sensor points and day rows one file may hold (the body limit of the page is 32 MiB; these keep a hand-made file from using the memory of the server).</summary>
    public const int MostReadings = 100_000, MostPoints = 3_000_000, MostIds = 200;

    public string Format { get; init; } = FormatName;
    public int Version { get; init; } = CurrentVersion;
    /// <summary>When the file was made (text of the exporter, shown on the page; not read).</summary>
    public string? Exported { get; init; }
    /// <summary>Readings per meter id (<see cref="Meters.All"/>); a meter that is not in the file is not touched by the import.</summary>
    public Dictionary<string, List<ImportReading>> Readings { get; init; } = [];
    /// <summary>The settings doc, exactly the shape of <c>zaehler_config</c>; null: the settings stay.</summary>
    public JsonNode? Config { get; init; }
    /// <summary>The hourly change per statistic id (the start is a full hour in ms).</summary>
    public Dictionary<string, List<Pair>> Sensors { get; init; } = [];
    /// <summary>Home Assistant's own day rows per <c>categories()</c> id (the start is the local day's start in ms): the other side of the row check. Not stored.</summary>
    public Dictionary<string, List<Pair>> Days { get; init; } = [];

    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 64 };

    /// <summary>The file as JSON (what is kept in <c>import_pending</c>).</summary>
    public byte[] ToJson() => JsonSerializer.SerializeToUtf8Bytes(this, Options);

    /// <summary>The file as <see cref="ToJson"/> kept it: already checked, so only read.</summary>
    public static ImportFile FromStored(string json) => JsonSerializer.Deserialize<ImportFile>(json, Options) ?? throw new InvalidOperationException("The stored import file is empty.");

    /// <summary>Reads a file. Times of the readings become ISO instants, readings are sorted by time. A failure is <c>Invalid</c> with the code and a line for the owner.</summary>
    public static Result<ImportFile> Parse(ReadOnlySpan<byte> json)
    {
        ImportFile? file;
        try { file = JsonSerializer.Deserialize<ImportFile>(json, Options); }
        catch (JsonException e) { return Error.Invalid("not_json", "The file is not valid JSON in this format: " + e.Message.Split('.')[0]); }
        if (file is null) return Error.Invalid("not_json", "The file is empty.");
        if (file.Format != FormatName) return Error.Invalid("wrong_format", $"The file is not a {FormatName} file.");
        if (file.Version != CurrentVersion) return Error.Invalid("version", $"The file has version {file.Version}; this app reads version {CurrentVersion}.");
        if (file.Config is not null and not JsonObject) return Error.Invalid("bad_config", "config must be an object.");
        var (fileReadings, fileSensors, fileDays) = (file.Readings ?? [], file.Sensors ?? [], file.Days ?? []);

        var count = 0;
        var readings = new Dictionary<string, List<ImportReading>>();
        foreach (var (meter, list) in fileReadings)
        {
            if (Meters.All.All(m => m.Id != meter)) return Error.Invalid("unknown_meter", $"readings: unknown meter '{meter}'.");
            var clean = new List<ImportReading>(list?.Count ?? 0);
            foreach (var (r, i) in (list ?? []).Select((r, i) => (r, i)))
            {
                if (r is null || !JsTime.TryParse(r.T, out var ms) || ms < -62135596800000L || ms > 253402300799000L) return Error.Invalid("bad_reading", $"readings.{meter}[{i}]: the time is not a date.");
                if (r.V < 0 || r.V >= 1_000_000_000_000m) return Error.Invalid("bad_reading", $"readings.{meter}[{i}]: the value is out of range.");
                var serial = string.IsNullOrWhiteSpace(r.Serial) ? null : r.Serial.Trim();
                if (serial is { Length: > 64 } || serial is not null && serial.Any(char.IsControl)) return Error.Invalid("bad_reading", $"readings.{meter}[{i}]: the serial number is not valid.");
                clean.Add(new ImportReading(JsTime.Iso(ms), r.V, r.Neu, serial));
            }
            count += clean.Count;
            if (count > MostReadings) return Error.Invalid("too_many", "The file holds too many readings.");
            readings[meter] = [.. clean.OrderBy(r => r.Ms)];
        }

        var points = 0;
        foreach (var (name, set, hours) in new[] { ("sensors", fileSensors, true), ("days", fileDays, false) })
        {
            if (set.Count > MostIds) return Error.Invalid("too_many", $"{name}: too many statistic ids.");
            foreach (var (id, list) in set)
            {
                if (id.Length is 0 or > 200 || id.Any(char.IsControl)) return Error.Invalid("bad_points", $"{name}: a statistic id is not valid.");
                points += list?.Count ?? 0;
                if (points > MostPoints) return Error.Invalid("too_many", "The file holds too many points.");
                foreach (var p in list ?? [])
                    if (Math.Abs(p.Change) >= 100_000_000_000m || p.Start is < 0 or > 253402300799000L || hours && p.Start % JsTime.HourMs != 0)
                        return Error.Invalid("bad_points", $"{name}.{id}: a point has a start that is not " + (hours ? "a full hour" : "a time") + " or a change out of range.");
            }
        }
        return new ImportFile { Exported = file.Exported is { Length: > 40 } text ? text[..40] : file.Exported, Readings = readings, Config = file.Config, Sensors = fileSensors.ToDictionary(k => k.Key, k => k.Value ?? []), Days = fileDays.ToDictionary(k => k.Key, k => k.Value ?? []) };
    }
}
