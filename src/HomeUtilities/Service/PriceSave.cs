using System.Text.Json.Nodes;
using Base.Core;
using HomeUtilities.Logic;

namespace HomeUtilities.Service;

/// <summary>
/// What the three price services share: read the config, apply one <see cref="ConfigEdit"/> to a copy, check the copy with <see cref="ConfigCheck"/>, save it (the store keeps the old one in the history, in the same
/// transaction). Two owners who save at the very same moment: the later one wins, the earlier one stays in the history.
/// </summary>
public static class PriceSave
{
    public static async ValueTask<Result> ApplyAsync(IHomeStore store, Guid by, Func<JsonNode, EditResult> edit, CancellationToken ct)
    {
        var config = await store.ConfigAsync(ct);
        if (config is null) return Error.Invalid(ConfigEdit.Codes.NoConfig, "There is no config yet; import first.");
        var edited = edit(config);
        if (!edited.Ok) return Failure(edited.Code!);
        var problems = ConfigCheck.Validate(edited.Doc);
        if (problems.Count > 0) return Error.Invalid("config_invalid", problems[0]);
        await store.SaveConfigAsync(edited.Doc!, by, ct);
        return Result.Success;
    }

    /// <summary>The error of an edit's code: a wrong date or value names its field (FORM-02), the others have no field.</summary>
    public static Error Failure(string code)
    {
        string? field = null, fieldCode = null;
        switch (code)
        {
            case ConfigEdit.Codes.Date: (field, fieldCode) = ("from", Validator.NotValid); break;
            case ConfigEdit.Codes.DateTooEarly: (field, fieldCode) = ("from", "date_too_early"); break;
            case ConfigEdit.Codes.Value: (field, fieldCode) = ("value", Validator.OutOfRange); break;
            case ConfigEdit.Codes.Year: (field, fieldCode) = ("year", Validator.NotValid); break;
        }
        return field is null
            ? Error.Invalid(code, "The change is not possible: " + code)
            : new Error(ErrorKind.Invalid, "invalid", "Some fields are not valid.", new Dictionary<string, string> { [field] = fieldCode! });
    }
}
