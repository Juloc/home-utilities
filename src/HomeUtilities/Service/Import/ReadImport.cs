using Base.Accounts;
using Base.Core;
using Base.Service;
using HomeUtilities.Data.Import;
using HomeUtilities.Logic;

namespace HomeUtilities.Service.Import;

/// <summary>What the page shows of a pending file: the plan with its counts, the config check and the row check.</summary>
public sealed record ImportPreview(string? Exported, DateTimeOffset ExpiresAt, ImportPlan Plan, IReadOnlyList<string> ConfigErrors, RowCheckResult RowCheck);

/// <summary>
/// The preview of a pending file (docs/ARCHITECTURE.md section 5): what an import would do now (<see cref="ImportPlan"/>), whether the settings of the file are good (<see cref="ConfigCheck"/>), and the row check: the app's year
/// totals per statistic id, calculated from the readings and sensor hours as they would be after the import, against Home Assistant's own day rows of the file. A read; nothing is written. The owner's own file only.
/// </summary>
[NoTool("the owner's import of a file")]
public sealed class ReadImport : Service<Guid, ImportPreview>
{
    public override ServiceInfo Info => new(Op.Read, BasePermissions.Settings);

    protected override async ValueTask<Result<ImportPreview>> Run(Call<Guid> c)
    {
        var batch = c.Sql.Batch();
        var load = new ImportLoad(batch, c.In, c.UserId);
        await batch.RunAsync(c.Ct);
        if (!load.Found) return Error.NotFound("import.gone", "The file is not there any more.");
        var (file, state) = (load.File(), load.State());
        var plan = ImportPlan.Make(file, state);
        var config = file.Config ?? state.Config;
        var errors = file.Config is null ? [] : ConfigCheck.Validate(file.Config);
        var rows = RowCheck.Run(config, plan.ReadingsAfter(state), plan.SensorHoursAfter(state.SensorHours), file.Days);
        return new ImportPreview(file.Exported, load.ExpiresAt, plan, errors, rows);
    }
}
