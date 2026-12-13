using System.Text.Json.Nodes;
using HomeUtilities.Logic;

namespace HomeUtilities.Data.Import;

/// <summary>A reading of the database as the plan needs it.</summary>
public sealed record StoredRow(Guid Id, string Meter, long Ms, decimal Value, bool New, string? Serial, string Source);

/// <summary>The database as the plan sees it: every reading, what was deleted in the app, the settings and every sensor hour.</summary>
public sealed record ImportState(IReadOnlyList<StoredRow> Readings, IReadOnlySet<(string Meter, long Ms)> Deleted, JsonNode? Config, RowSet SensorHours);

public sealed record NewRow(string Meter, long Ms, decimal Value, bool New, string? Serial);
public sealed record ChangedRow(Guid Id, decimal Value, bool New, string? Serial);

/// <summary>What the import would do to one meter (the counts of the preview).</summary>
public sealed record MeterPlan(string Meter, int InFile, int FileDuplicates, int New, int AlreadyThere, int Changed, int SkippedDeleted, int Removed, int Replaced);

/// <summary>What the import would do to the sensor hours of one statistic id.</summary>
public sealed record SensorPlan(string Id, int Hours, int New, int Changed, long First, long Last);

public enum ConfigPlan { NotInFile, New, Changed, Same }

/// <summary>
/// The rules of the import (docs/ARCHITECTURE.md section 5, docs/IMPORT-FORMAT.md), pure: the file and the database go in, the changes come out. The preview shows them and "Übernehmen" writes exactly them, so what was seen is what is done.
/// <list type="bullet">
/// <item>A reading of the file at a time that is in <c>reading_deleted</c> is skipped (it was deleted in the app).</item>
/// <item>A reading whose meter and time exist already is skipped; when the stored one has the source "import", the file wins (the value, the new-meter mark and the serial are brought up to date).</item>
/// <item>Imported readings of a meter the file names, that the file no longer has, are removed: the file replaces the earlier import.</item>
/// <item>A reading entered by hand or photo with the same meter, a value within 0.001 and less than two hours from a reading of the file is a duplicate and is removed for the imported one.</item>
/// <item>The second time the same file is imported, nothing changes.</item>
/// </list>
/// </summary>
public sealed class ImportPlan
{
    public const decimal DuplicateValue = 0.001m;
    public const long DuplicateMs = 2 * JsTime.HourMs;

    public IReadOnlyList<MeterPlan> Meters { get; private init; } = [];
    public IReadOnlyList<NewRow> Inserts { get; private init; } = [];
    public IReadOnlyList<ChangedRow> Changes { get; private init; } = [];
    /// <summary>Imported readings the file no longer has, and by hand or photo readings that are duplicates of a reading of the file.</summary>
    public IReadOnlyList<Guid> Deletes { get; private init; } = [];
    public IReadOnlyList<SensorPlan> Sensors { get; private init; } = [];
    /// <summary>The hours to write (new or changed), per id.</summary>
    public IReadOnlyDictionary<string, List<Pair>> SensorWrites { get; private init; } = new Dictionary<string, List<Pair>>();
    public ConfigPlan Config { get; private init; }

    public bool ChangesNothing => Inserts.Count == 0 && Changes.Count == 0 && Deletes.Count == 0 && SensorWrites.Count == 0 && Config is ConfigPlan.NotInFile or ConfigPlan.Same;

    public static ImportPlan Make(ImportFile file, ImportState db)
    {
        var meters = new List<MeterPlan>();
        var inserts = new List<NewRow>();
        var changes = new List<ChangedRow>();
        var deletes = new List<Guid>();

        foreach (var (meter, list) in file.Readings.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            var stored = db.Readings.Where(r => r.Meter == meter).ToList();
            var byTime = stored.ToDictionary(r => r.Ms);
            int dupFile = 0, fresh = 0, there = 0, changed = 0, skipped = 0, removed = 0, replaced = 0;
            var kept = new Dictionary<long, ImportReading>();      // the readings of the file that stay in play, by time
            foreach (var r in list)
            {
                var ms = r.Ms;
                if (db.Deleted.Contains((meter, ms))) { skipped++; continue; }
                if (!kept.TryAdd(ms, r)) dupFile++;       // the first of two readings at one time counts
            }
            foreach (var (ms, r) in kept.OrderBy(k => k.Key))
            {
                if (!byTime.TryGetValue(ms, out var have)) { inserts.Add(new NewRow(meter, ms, r.V, r.Neu, r.Serial)); fresh++; continue; }
                if (have.Source != "import") { there++; continue; }
                if (Same(have, r)) there++;
                else { changes.Add(new ChangedRow(have.Id, r.V, r.Neu, r.Serial)); changed++; }
            }
            // earlier imports the file does not have any more (a time the app has deleted counted as absent above)
            foreach (var have in stored.Where(s => s.Source == "import" && !kept.ContainsKey(s.Ms))) { deletes.Add(have.Id); removed++; }
            // entered by hand: a duplicate of a reading that is imported (new, or imported before), taken out for the imported one. A reading of the file that a hand reading holds the time of is skipped, so it is no duplicate of anything.
            var imported = kept.Where(k => !byTime.TryGetValue(k.Key, out var at) || at.Source == "import").Select(k => k.Value).ToList();
            foreach (var have in stored.Where(s => s.Source != "import"))
                if (imported.Any(r => Math.Abs(r.Ms - have.Ms) < DuplicateMs && Math.Abs(r.V - have.Value) <= DuplicateValue)) { deletes.Add(have.Id); replaced++; }
            meters.Add(new MeterPlan(meter, list.Count, dupFile, fresh, there, changed, skipped, removed, replaced));
        }

        var sensors = new List<SensorPlan>();
        var writes = new Dictionary<string, List<Pair>>();
        foreach (var (id, points) in file.Sensors.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            var have = new Dictionary<long, decimal>();
            foreach (var row in db.SensorHours.Of(id)) have[row.Start] = row.Change;
            var seen = new HashSet<long>();
            var write = new List<Pair>();
            int fresh = 0, changed = 0;
            foreach (var p in points)
            {
                if (!seen.Add(p.Start)) continue;       // the first of two points at one hour counts
                var change = Math.Round(p.Change, 6, MidpointRounding.AwayFromZero);
                if (!have.TryGetValue(p.Start, out var old)) { fresh++; write.Add(p with { Change = change }); }
                else if (old != change) { changed++; write.Add(p with { Change = change }); }
            }
            if (write.Count > 0) writes[id] = write;
            sensors.Add(new SensorPlan(id, seen.Count, fresh, changed, seen.Count == 0 ? 0 : seen.Min(), seen.Count == 0 ? 0 : seen.Max()));
        }

        var config = file.Config is null ? ConfigPlan.NotInFile : db.Config is null ? ConfigPlan.New : JsonNode.DeepEquals(db.Config, file.Config) ? ConfigPlan.Same : ConfigPlan.Changed;
        return new ImportPlan { Meters = meters, Inserts = inserts, Changes = changes, Deletes = deletes, Sensors = sensors, SensorWrites = writes, Config = config };
    }

    private static bool Same(StoredRow have, ImportReading r) =>
        have.Value == Math.Round(r.V, 6, MidpointRounding.AwayFromZero) && have.New == r.Neu && (have.Serial ?? "") == (r.Serial ?? "");

    /// <summary>The readings as the logic reads them after the plan is written: stored ones minus what goes, with the changes, plus the new ones, oldest first.</summary>
    public Dictionary<string, List<Reading>> ReadingsAfter(ImportState db)
    {
        var gone = Deletes.ToHashSet();
        var changed = Changes.ToDictionary(c => c.Id);
        var rows = db.Readings.Where(r => !gone.Contains(r.Id)).Select(r => changed.TryGetValue(r.Id, out var c) ? (r.Meter, r.Ms, V: c.Value, c.New) : (r.Meter, r.Ms, V: r.Value, r.New))
            .Concat(Inserts.Select(i => (i.Meter, i.Ms, V: i.Value, i.New)));
        var result = HomeUtilities.Logic.Meters.All.ToDictionary(m => m.Id, _ => new List<Reading>());
        foreach (var r in rows.OrderBy(r => r.Ms)) result[r.Meter].Add(new Reading(JsTime.Iso(r.Ms), Math.Round(r.V, 6, MidpointRounding.AwayFromZero), r.New));
        return result;
    }

    /// <summary>Every sensor hour after the plan is written: the stored ones with the writes put over them.</summary>
    public RowSet SensorHoursAfter(RowSet stored)
    {
        var all = new RowSet();
        foreach (var (id, rows) in stored) all[id] = rows;
        foreach (var (id, write) in SensorWrites)
        {
            var map = stored.Of(id).ToDictionary(r => r.Start, r => r.Change);
            foreach (var p in write) map[p.Start] = p.Change;
            all[id] = [.. map.OrderBy(k => k.Key).Select(k => new Row(k.Key, k.Value))];
        }
        return all;
    }
}
