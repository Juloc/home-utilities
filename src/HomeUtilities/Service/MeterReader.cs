using Base.Core;
using HomeUtilities.Logic;

namespace HomeUtilities.Service;

/// <summary>
/// STOPGAP until base 2.0.1: AI with an image. The base's <c>HubAi</c> cannot send an image yet, and the app has no client of its own (AI-01), so this answers
/// <c>ai.unsupported_input</c> and the page lets the person type the value. When the base has it, the call becomes
/// <c>AskAsync(person, purpose, system, text, images: IReadOnlyList&lt;(string MediaType, byte[] Data)&gt;, ct)</c> with the purpose key <see cref="Purpose"/>,
/// the system text <see cref="MeterPhoto.System"/>, and the answer goes through <see cref="MeterPhoto.Parse"/>; a refusal <c>ai.files_not_allowed</c> is passed on as it is.
/// </summary>
public sealed class MeterReader : IMeterReader
{
    /// <summary>The purpose key of the AI call (shown to the person in the AI settings).</summary>
    public const string Purpose = "readings.photo";

    public Task<Result<MeterRead>> ReadAsync(Guid person, byte[] jpeg, string mediaType, CancellationToken ct) =>
        Task.FromResult<Result<MeterRead>>(new Error(ErrorKind.Unavailable, "ai.unsupported_input", "The AI cannot read photos yet."));
}
