using Base.Core;
using HomeUtilities.Logic;

namespace HomeUtilities.Service;

/// <summary>Reads a meter photo with the AI of the centre (AI-01: only through the base). Needs the permission <c>readings.write</c> of the caller, checked by the page.</summary>
/// <summary>STOPGAP until base 2.0.1: the base will have <c>AiImage</c> (png, jpeg, webp, gif; at most 4, shrunk to 2048 px); the swap is a using change.</summary>
public sealed record AiImage(string MediaType, byte[] Data);

public interface IMeterReader
{
    /// <summary>The value, meter number and kind the AI read from <paramref name="jpeg"/>, or an error with a code that has a text (<c>ai_unsupported_input</c>, <c>ai_files_not_allowed</c>, <c>photo.bad_answer</c>, ...); the page then falls back to typing.</summary>
    Task<Result<MeterRead>> ReadAsync(Guid person, byte[] jpeg, string mediaType, CancellationToken ct);
}
