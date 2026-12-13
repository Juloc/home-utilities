using Base.Core;
using HomeUtilities.Logic;

namespace HomeUtilities.Service;

/// <summary>Reads a meter photo with the AI of the centre (AI-01: only through the base). Needs the permission <c>readings.write</c> of the caller, checked by the page.</summary>
public interface IMeterReader
{
    /// <summary>The value, meter number and kind the AI read from <paramref name="jpeg"/>, or an error with a code that has a text (<c>ai.unsupported_input</c>, <c>ai.files_not_allowed</c>, <c>photo.bad_answer</c>, ...); the page then falls back to typing.</summary>
    Task<Result<MeterRead>> ReadAsync(Guid person, byte[] jpeg, string mediaType, CancellationToken ct);
}
