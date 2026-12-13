using System.Text.Json.Nodes;
using HomeUtilities.Logic;
using HomeUtilities.Service;

namespace HomeUtilities.Tests;

/// <summary>A store in memory, fed from the golden file: what the page models read in a test, and what the form of /ablesen writes.</summary>
internal sealed class FakeHomeStore(JsonNode? config, Dictionary<string, List<Reading>> readings, RowSet hours) : IHomeStore
{
    public static FakeHomeStore Golden() => new(GoldenFile.Config, GoldenFile.Readings.ToDictionary(kv => kv.Key, kv => kv.Value.ToList()), GoldenFile.SensorHours);

    public List<NewReading> Added { get; } = [];
    public List<string> Deleted { get; } = [];

    public Task<JsonNode?> ConfigAsync(CancellationToken ct = default) => Task.FromResult(config);

    public Task<Dictionary<string, List<Reading>>> ReadingsAsync(CancellationToken ct = default) => Task.FromResult(readings);

    public Task<StoredReading?> LastReadingAsync(string meterId, CancellationToken ct = default) =>
        Task.FromResult<StoredReading?>(readings.TryGetValue(meterId, out var l) && l.OrderBy(r => r.Ms).LastOrDefault() is { } r
            ? new StoredReading(Guid.NewGuid(), meterId, DateTimeOffset.FromUnixTimeMilliseconds(r.Ms), r.V, r.Neu, null, "hand") : null);

    public Task SaveConfigAsync(JsonNode doc, Guid by, CancellationToken ct = default) => Task.CompletedTask;

    public Task<RowSet> SensorHoursAsync(CancellationToken ct = default) => Task.FromResult(hours);

    public Task<bool> AddReadingAsync(NewReading reading, Guid by, CancellationToken ct = default) { Added.Add(reading); return Task.FromResult(true); }

    public Task<bool> DeleteLastReadingAsync(string meterId, Guid by, CancellationToken ct = default) { Deleted.Add(meterId); return Task.FromResult(true); }
}
