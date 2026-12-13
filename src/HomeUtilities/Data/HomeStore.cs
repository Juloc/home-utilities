using System.Text.Json.Nodes;
using Base.Core;
using Base.Data;
using HomeUtilities.Logic;
using HomeUtilities.Service;
using Npgsql;

namespace HomeUtilities.Data;

/// <summary>
/// The household's data in PostgreSQL, behind the contract of <see cref="IHomeStore"/> (docs/DECISIONS.md, DATA-03: readings, settings and sensor hours belong to the household, so no statement names an owner
/// but the writes remember who made them). Plain SQL through Base.Data (DATA-01). Reads go over the read source, writes over the write source. A reading is written or deleted one row at a time, never as a set
/// (ha-zaehler lesson "a reading was lost"); a delete is remembered in <c>reading_deleted</c>, so an import never brings it back.
/// </summary>
public sealed class HomeStore(DataSources sources) : IHomeStore
{
    public async Task<JsonNode?> ConfigAsync(CancellationToken ct = default)
    {
        var docs = await sources.Read.QueryAsync("select doc::text from home_config where id = 1", r => r.GetString(0), ct);
        return docs.Count == 0 ? null : JsonNode.Parse(docs[0]);
    }

    public async Task SaveConfigAsync(JsonNode doc, Guid by, CancellationToken ct = default)
    {
        await using var tx = await SqlTx.BeginAsync(sources.Write, ct);
        await HomeWrites.SaveConfigAsync(tx, doc, by, ct);
        await tx.CommitAsync(ct);
    }

    public async Task<Dictionary<string, List<Reading>>> ReadingsAsync(CancellationToken ct = default)
    {
        var rows = await sources.Read.QueryAsync("select meter_id, taken_at, value, new_meter from reading order by meter_id, taken_at", r => (Meter: r.GetString(0), At: r.Time(1), Value: r.GetDecimal(2), New: r.GetBoolean(3)), ct);
        var result = Meters.All.ToDictionary(m => m.Id, _ => new List<Reading>());
        foreach (var r in rows) result[r.Meter].Add(new Reading(JsTime.Iso(r.At.ToUnixTimeMilliseconds()), r.Value, r.New));
        return result;
    }

    public async Task<StoredReading?> LastReadingAsync(string meterId, CancellationToken ct = default)
    {
        var rows = await sources.Read.QueryAsync(
            "select id, meter_id, taken_at, value, new_meter, serial, source from reading where meter_id = $1 order by taken_at desc limit 1",
            r => new StoredReading(r.GetGuid(0), r.GetString(1), r.Time(2), r.GetDecimal(3), r.GetBoolean(4), r.TextOrNull(5), r.GetString(6)), ct, meterId);
        return rows.Count == 0 ? null : rows[0];
    }

    public async Task<RowSet> SensorHoursAsync(CancellationToken ct = default)
    {
        var rows = await sources.Read.QueryAsync("select statistic_id, start, change from sensor_hour order by statistic_id, start", r => (Id: r.GetString(0), Start: r.Time(1).ToUnixTimeMilliseconds(), Change: r.GetDecimal(2)), ct);
        var set = new RowSet();
        foreach (var r in rows)
        {
            if (!set.TryGetValue(r.Id, out var list)) set[r.Id] = list = [];
            list.Add(new Row(r.Start, r.Change));
        }
        return set;
    }

    public async Task<bool> AddReadingAsync(NewReading reading, Guid by, CancellationToken ct = default) =>
        // the unique key (meter, time) decides: a second reading at the same meter and time is not written
        await sources.Write.ExecAsync(
            "insert into reading (id, meter_id, taken_at, value, new_meter, serial, source, created_by) values ($1, $2, $3, $4, $5, $6, 'hand', $7) on conflict (meter_id, taken_at) do nothing",
            ct, Ids.New(), reading.MeterId, reading.TakenAt.ToUniversalTime(), reading.Value, reading.NewMeter, reading.Serial, by) == 1;

    public async Task<bool> DeleteLastReadingAsync(string meterId, Guid by, CancellationToken ct = default) =>
        // one statement: the newest reading goes and is remembered in the same moment
        await sources.Write.ExecAsync(
            """
            with gone as (
              delete from reading where id = (select id from reading where meter_id = $1 order by taken_at desc limit 1)
              returning meter_id, taken_at)
            insert into reading_deleted (meter_id, taken_at, deleted_at, deleted_by)
            select meter_id, taken_at, now(), $2 from gone
            on conflict (meter_id, taken_at) do update set deleted_at = excluded.deleted_at, deleted_by = excluded.deleted_by
            """, ct, meterId, by) == 1;
}

/// <summary>The writes of the settings that take a transaction somebody else opened (the import's apply): the old doc goes into the history first, then the new one is saved.</summary>
public static class HomeWrites
{
    /// <summary>Saves the settings doc; false (and nothing written) when it is the doc that is stored already.</summary>
    public static async ValueTask<bool> SaveConfigAsync(SqlTx tx, JsonNode doc, Guid by, CancellationToken ct)
    {
        var text = doc.ToJsonString();
        var same = await tx.QueryAsync("select doc = $1::jsonb from home_config where id = 1", r => r.GetBoolean(0), ct, text);
        if (same.Count == 1 && same[0]) return false;
        await tx.ExecAsync("insert into home_config_history (doc, saved_at, saved_by) select doc, now(), $1 from home_config where id = 1", ct, by);
        await tx.ExecAsync(
            "insert into home_config (id, doc, updated_at, updated_by) values (1, $1::jsonb, now(), $2) on conflict (id) do update set doc = excluded.doc, updated_at = excluded.updated_at, updated_by = excluded.updated_by",
            ct, text, by);
        return true;
    }
}
