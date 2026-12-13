using System.Text.Json.Nodes;
using HomeUtilities.Logic;

namespace HomeUtilities.Service;

/// <summary>A reading as stored: <see cref="Source"/> is hand, photo or import.</summary>
public sealed record StoredReading(Guid Id, string MeterId, DateTimeOffset TakenAt, decimal Value, bool NewMeter, string? Serial, string Source)
{
    /// <summary>The reading as the logic reads it (<see cref="Reading.T"/> is the ISO instant).</summary>
    public Reading ToLogic() => new(JsTime.Iso(TakenAt.ToUnixTimeMilliseconds()), Value, NewMeter);
}

/// <summary>A reading typed on /ablesen.</summary>
public sealed record NewReading(string MeterId, DateTimeOffset TakenAt, decimal Value, bool NewMeter, string? Serial);

/// <summary>
/// The contract between the data layer (builder 2a implements it in Data/ and registers it) and the pages (builder 2b only calls it).
/// The household's data: everyone with readings.read sees it (docs/DECISIONS.md). Readings are written one row at a time, never as a set.
/// </summary>
public interface IHomeStore
{
    /// <summary>The settings doc (shape of zaehler_config), or null before the first import.</summary>
    Task<JsonNode?> ConfigAsync(CancellationToken ct = default);

    /// <summary>Every reading per meter id, oldest first, as the logic reads them.</summary>
    Task<Dictionary<string, List<Reading>>> ReadingsAsync(CancellationToken ct = default);

    /// <summary>The newest reading of a meter, or null.</summary>
    Task<StoredReading?> LastReadingAsync(string meterId, CancellationToken ct = default);

    /// <summary>Saves the settings doc (home_config, id 1); the old doc is copied into home_config_history first, in the same transaction. Nothing is written when the doc is the stored one. Only <c>base.settings</c> may call it (the page or service that does names that permission).</summary>
    Task SaveConfigAsync(JsonNode doc, Guid by, CancellationToken ct = default);

    /// <summary>The hourly rows of every sensor statistic.</summary>
    Task<RowSet> SensorHoursAsync(CancellationToken ct = default);

    /// <summary>Saves a reading with source "hand"; false when that meter already has a reading at that time.</summary>
    Task<bool> AddReadingAsync(NewReading reading, Guid by, CancellationToken ct = default);

    /// <summary>Deletes the newest reading of a meter and remembers it in reading_deleted; false when there is none.</summary>
    Task<bool> DeleteLastReadingAsync(string meterId, Guid by, CancellationToken ct = default);
}
