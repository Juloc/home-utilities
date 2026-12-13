using Base.Accounts;
using Base.Core;
using Base.Service;
using HomeUtilities.Data;
using HomeUtilities.Data.Import;
using HomeUtilities.Logic;

namespace HomeUtilities.Service.Import;

/// <summary>What "Übernehmen" did, for the note after it.</summary>
public sealed record ImportDone(int Readings, int Hours, bool Config);

/// <summary>
/// "Übernehmen": writes the plan of the pending file in ONE transaction (docs/ARCHITECTURE.md section 5), then drops the file. It replaces readings, sensor hours and settings of the household, so it names a step-up (AUTH-15; the button of the page is
/// the confirmation). The plan is made again here from the database as it is now, so what is written is what the rules say at this moment. The settings of the file must pass <see cref="ConfigCheck"/>. The owner's own, unexpired file only; the file is
/// taken out of its table first, so a second press of the button finds nothing.
/// </summary>
[NoTool("has a step-up")]
public sealed class ApplyImport : Service<Guid, ImportDone>
{
    /// <summary>Hours go to the database in pieces of this many rows (one statement each).</summary>
    private const int Chunk = 50_000;

    public override ServiceInfo Info => new(Op.Write, BasePermissions.Settings) { StepUp = "import.apply" };

    protected override async ValueTask<Result<ImportDone>> Run(Call<Guid> c)
    {
        // the lock on the pending row: two presses at the same time cannot both write
        var taken = await c.Tx.QueryAsync($"delete from import_pending where id = $1 and created_by = $2 and created_at > now() - interval '{ImportLoad.Life}' returning payload::text", r => r.GetString(0), c.Ct, c.In, c.UserId);
        if (taken.Count == 0) return Error.NotFound("import.gone", "The file is not there any more.");
        var file = ImportFile.FromStored(taken[0]);
        if (file.Config is not null && ConfigCheck.Validate(file.Config).Count > 0) return Error.Invalid("config_invalid", "The settings of the file are not good.");

        var batch = c.Tx.Batch();
        var load = new ImportLoad(batch, null, c.UserId);
        await batch.RunAsync(c.Ct);
        var plan = ImportPlan.Make(file, load.State());

        if (plan.Deletes.Count > 0) await c.Tx.ExecAsync("delete from reading where id = any($1)", c.Ct, plan.Deletes.ToArray());
        if (plan.Changes.Count > 0)
            await c.Tx.ExecAsync("update reading r set value = u.value, new_meter = u.new_meter, serial = u.serial from unnest($1::uuid[], $2::numeric[], $3::boolean[], $4::text[]) as u(id, value, new_meter, serial) where r.id = u.id", c.Ct,
                plan.Changes.Select(x => x.Id).ToArray(), plan.Changes.Select(x => x.Value).ToArray(), plan.Changes.Select(x => x.New).ToArray(), plan.Changes.Select(x => x.Serial).ToArray());
        if (plan.Inserts.Count > 0)
            await c.Tx.ExecAsync("insert into reading (id, meter_id, taken_at, value, new_meter, serial, source, created_by) select u.id, u.meter, u.moment, u.value, u.new_meter, u.serial, 'import', $7 from unnest($1::uuid[], $2::text[], $3::timestamptz[], $4::numeric[], $5::boolean[], $6::text[]) as u(id, meter, moment, value, new_meter, serial) on conflict (meter_id, taken_at) do nothing", c.Ct,
                plan.Inserts.Select(_ => Ids.New()).ToArray(), plan.Inserts.Select(x => x.Meter).ToArray(), plan.Inserts.Select(x => DateTimeOffset.FromUnixTimeMilliseconds(x.Ms)).ToArray(),
                plan.Inserts.Select(x => x.Value).ToArray(), plan.Inserts.Select(x => x.New).ToArray(), plan.Inserts.Select(x => x.Serial).ToArray(), c.UserId);
        var hours = 0;
        foreach (var (id, points) in plan.SensorWrites)
            for (var i = 0; i < points.Count; i += Chunk)
            {
                var part = points.Skip(i).Take(Chunk).ToArray();
                hours += await c.Tx.ExecAsync("insert into sensor_hour (statistic_id, start, change) select $1, u.start, u.change from unnest($2::timestamptz[], $3::numeric[]) as u(start, change) on conflict (statistic_id, start) do update set change = excluded.change", c.Ct,
                    id, part.Select(p => DateTimeOffset.FromUnixTimeMilliseconds(p.Start)).ToArray(), part.Select(p => p.Change).ToArray());
            }
        var config = file.Config is not null && await HomeWrites.SaveConfigAsync(c.Tx, file.Config, c.UserId, c.Ct);
        return new ImportDone(plan.Inserts.Count + plan.Changes.Count, hours, config);
    }
}
