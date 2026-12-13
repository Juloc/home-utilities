using System.Text.Json.Nodes;
using Base.Data;
using HomeUtilities.Data.Import;
using HomeUtilities.Logic;

namespace HomeUtilities.Service.Import;

/// <summary>
/// The database as the plan of an import needs it (<see cref="ImportState"/>), read in ONE trip with the pending file: the same statements for the preview (the read connection) and for "Übernehmen" (inside its transaction).
/// The data belongs to the household (DATA-03 of docs/DECISIONS.md), so only the pending row names its owner.
/// </summary>
internal sealed class ImportLoad
{
    private readonly SqlBatch.Rows<(string Payload, DateTimeOffset Expires)> _pending;
    private readonly SqlBatch.Rows<StoredRow> _readings;
    private readonly SqlBatch.Rows<(string Meter, long Ms)> _deleted;
    private readonly SqlBatch.Rows<string> _config;
    private readonly SqlBatch.Rows<(string Id, long Start, decimal Change)> _hours;

    /// <summary>The pending file lives one hour (docs/ARCHITECTURE.md section 5).</summary>
    public const string Life = "1 hour";

    public ImportLoad(SqlBatch batch, Guid? pendingId, Guid owner)
    {
        // the owner's own, not expired: another person's file, an expired or a missing one is "not found" and nothing else
        // no id: the file was taken out already (the apply), only the state of the database is read
        _pending = pendingId is null ? new SqlBatch.Rows<(string, DateTimeOffset)>(_ => default) : batch.Add($"select payload::text, created_at + interval '{Life}' from import_pending where id = $1 and created_by = $2 and created_at > now() - interval '{Life}'", r => (r.GetString(0), r.GetFieldValue<DateTimeOffset>(1)), pendingId, owner);
        _readings = batch.Add("select id, meter_id, taken_at, value, new_meter, serial, source from reading",
            r => new StoredRow(r.GetGuid(0), r.GetString(1), r.GetFieldValue<DateTimeOffset>(2).ToUnixTimeMilliseconds(), r.GetDecimal(3), r.GetBoolean(4), r.IsDBNull(5) ? null : r.GetString(5), r.GetString(6)));
        _deleted = batch.Add("select meter_id, taken_at from reading_deleted", r => (r.GetString(0), r.GetFieldValue<DateTimeOffset>(1).ToUnixTimeMilliseconds()));
        _config = batch.Add("select doc::text from home_config where id = 1", r => r.GetString(0));
        _hours = batch.Add("select statistic_id, start, change from sensor_hour order by statistic_id, start", r => (r.GetString(0), r.GetFieldValue<DateTimeOffset>(1).ToUnixTimeMilliseconds(), r.GetDecimal(2)));
    }

    /// <summary>True when the pending file exists for its owner and has not expired.</summary>
    public bool Found => _pending.Items.Count == 1;

    public DateTimeOffset ExpiresAt => _pending.Items[0].Expires;

    /// <summary>The file as it was stored (checked when it was uploaded).</summary>
    public ImportFile File() => ImportFile.FromStored(_pending.Items[0].Payload);

    public ImportState State()
    {
        var hours = new RowSet();
        foreach (var h in _hours.Items)
        {
            if (!hours.TryGetValue(h.Id, out var list)) hours[h.Id] = list = [];
            list.Add(new Row(h.Start, h.Change));
        }
        return new ImportState(_readings.Items, _deleted.Items.ToHashSet(), _config.Items.Count == 0 ? null : JsonNode.Parse(_config.Items[0]), hours);
    }
}
