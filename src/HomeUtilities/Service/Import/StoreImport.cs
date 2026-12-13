using Base.Accounts;
using Base.Core;
using Base.Service;
using HomeUtilities.Data.Import;

namespace HomeUtilities.Service.Import;

/// <summary>The bytes of an uploaded export file.</summary>
public sealed record ImportUpload(byte[] Bytes);

/// <summary>
/// The first step of the import: checks the uploaded file (<see cref="ImportFile.Parse"/>) and keeps it in <c>import_pending</c> for its owner, one hour. A person has one pending file: a new upload replaces the old one, and every
/// expired file of anybody goes with it. Nothing of the file is logged. Only the owner of the settings (base.settings) may import.
/// </summary>
[NoTool("the owner's import of a file")]
public sealed class StoreImport : Service<ImportUpload, Guid>
{
    /// <summary>The page takes 32 MiB; a bigger file is refused here as well, whatever the page said.</summary>
    public const int MaxBytes = 32 * 1024 * 1024;

    public override ServiceInfo Info => new(Op.Write, BasePermissions.Settings);

    protected override Error? Validate(ImportUpload input)
    {
        var v = new Validator();
        if (input.Bytes.Length == 0) v.Fail("file", Validator.Required);
        else if (input.Bytes.Length > MaxBytes) v.Fail("file", Validator.TooLong);
        return v.Error;
    }

    protected override async ValueTask<Result<Guid>> Run(Call<ImportUpload> c)
    {
        var parsed = ImportFile.Parse(c.In.Bytes);
        if (!parsed.Ok) return parsed.Error!;
        var id = Ids.New();
        await c.Tx.ExecAsync($"delete from import_pending where created_by = $1 or created_at <= now() - interval '{ImportLoad.Life}'", c.Ct, c.UserId);
        await c.Tx.ExecAsync("insert into import_pending (id, created_by, created_at, payload) values ($1, $2, now(), $3::jsonb)", c.Ct, id, c.UserId, System.Text.Encoding.UTF8.GetString(parsed.Value.ToJson()));
        return id;
    }
}

/// <summary>Drops the owner's pending file (the button "Abbrechen"). Only the owner's own; another person's id changes nothing.</summary>
[NoTool("the owner's import of a file")]
public sealed class CancelImport : Service<Guid, None>
{
    public override ServiceInfo Info => new(Op.Write, BasePermissions.Settings);

    protected override async ValueTask<Result<None>> Run(Call<Guid> c)
    {
        await c.Tx.ExecAsync("delete from import_pending where id = $1 and created_by = $2", c.Ct, c.In, c.UserId);
        return new None();
    }
}
