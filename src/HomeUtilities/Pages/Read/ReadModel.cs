using System.Globalization;
using System.Text.Json.Nodes;
using HomeUtilities.Logic;
using HomeUtilities.Service;
using HomeUtilities.Yearly;

namespace HomeUtilities.ReadPages;

/// <summary>One meter on /ablesen: its last reading, the use since the one before, and for electricity what the sensors say it shows now.</summary>
public sealed record MeterRow(Meter Meter, Reading? Last, decimal? Plus, int? Days, decimal? Today);

/// <summary>What was typed on /ablesen. Everything is text, as the browser sends it; <see cref="Confirmed"/> is the tick "this is right" after a warning.</summary>
public sealed record ReadInput(string Meter, string Value, string Date, string Time, bool NewMeter, string Serial, bool Confirmed);

public enum ReadOutcome { Saved, Invalid, Blocked, Warned, Taken, NoSettings }

/// <summary>The answer to a try to save: <see cref="Fields"/> names the wrong fields (field to code), <see cref="Message"/> is the words of the check, <see cref="Before"/> the reading before, <see cref="Preview"/> how far the preview lay off.</summary>
public sealed record ReadResult(ReadOutcome Outcome, IReadOnlyDictionary<string, string>? Fields = null, string? Message = null, Reading? Before = null, int? Preview = null);

/// <summary>
/// The logic of /ablesen as the reading card had it (www/reading-card.js): the overview of the meters, and the check before a reading is saved. The check is <see cref="Checks.Check"/>: a block never saves, a warning saves
/// only after the person ticked that the number is right. Pure but for the store; the page only maps the result to words and a redirect.
/// </summary>
public static class ReadModel
{
    /// <summary>The overview: every meter with its last reading. <paramref name="hours"/> are the sensor hours (all of them; the window the card used is cut here).</summary>
    public static List<MeterRow> Overview(JsonNode? config, Dictionary<string, List<Reading>> readings, RowSet hours, long now) =>
        [.. Meters.MeterSet(config).Select(m => Row(m, readings.TryGetValue(m.Id, out var list) ? [.. list.OrderBy(r => r.Ms)] : [], hours, now))];

    private static MeterRow Row(Meter meter, List<Reading> list, RowSet hours, long now)
    {
        var last = list.LastOrDefault();
        var prev = list.Count > 1 ? list[^2] : null;
        decimal? plus = null;
        int? days = null;
        if (last is not null && prev is not null && !last.Neu)
        {
            days = (int)Math.Max(1, Math.Floor((last.Ms - prev.Ms) / (decimal)JsTime.DayMs + 0.5m));
            plus = Series.Round(last.V - prev.V);
        }
        return new MeterRow(meter, last, plus, days, meter.Id == "strom" ? Guess(meter, list, hours, now)?.Value : null);
    }

    /// <summary>The electricity meter as the sensors see it now (the card asked for the hours since its fourth last reading only). Null without sensors, readings or values.</summary>
    public static Expected? Guess(Meter meter, List<Reading> list, RowSet hours, long now)
    {
        if (meter.Measured is null || list.Count == 0) return null;
        var from = list.TakeLast(4).Min(r => r.Ms);
        var window = new RowSet();
        foreach (var id in meter.Measured.Add.Concat(meter.Measured.Less).Concat(meter.Minus ?? []).Distinct())
            if (hours.Of(id).Where(h => h.Start + JsTime.HourMs > from).ToList() is { Count: > 0 } rows) window[id] = rows;
        return Series.Expected(meter, list, window, now);
    }

    /// <summary>Checks what was typed and saves it. Nothing is written unless the answer is <see cref="ReadOutcome.Saved"/>.</summary>
    public static async Task<ReadResult> SaveAsync(IHomeStore store, ReadInput input, Guid by, long now, CancellationToken ct)
    {
        if (await store.ConfigAsync(ct) is not { } config) return new ReadResult(ReadOutcome.NoSettings);
        var meter = Meters.MeterSet(config).FirstOrDefault(m => m.Id == input.Meter);
        var errors = new Dictionary<string, string>();
        if (meter is null) errors["meter"] = "required";
        var value = Checks.ParseValue(input.Value);
        if (string.IsNullOrWhiteSpace(input.Value)) errors["value"] = "required";
        else if (value is null || value > 100_000_000) errors["value"] = "number";
        var ok = DateOnly.TryParseExact(input.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date);
        if (!ok) errors["date"] = "required";
        var timeOk = TimeOnly.TryParseExact(input.Time, ["HH:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time);
        if (!timeOk) errors["time"] = "required";
        var serial = input.Serial.Trim();
        if (serial.Length > 40) errors["serial"] = "too_long";
        if (errors.Count > 0 || meter is null || value is null) return new ReadResult(ReadOutcome.Invalid, errors);

        var t = $"{date:yyyy-MM-dd}T{time:HH:mm}:00";
        var all = await store.ReadingsAsync(ct);
        var list = all.TryGetValue(meter.Id, out var mine) ? mine : [];
        var check = Checks.Check(list, value.Value, t, input.NewMeter, now, meter.Limit);
        if (check.Block.Length > 0) return new ReadResult(ReadOutcome.Blocked, new Dictionary<string, string> { ["value"] = "check" }, check.Block, check.Before);
        if (check.Warn.Length > 0 && !input.Confirmed) return new ReadResult(ReadOutcome.Warned, null, check.Warn, check.Before);

        int? preview = null;
        if (meter.Id == "strom" && Guess(meter, [.. list.OrderBy(r => r.Ms)], await store.SensorHoursAsync(ct), now) is { } guess)
            preview = (int)Math.Abs(Math.Floor(value.Value - guess.Value + 0.5m));
        var saved = await store.AddReadingAsync(new NewReading(meter.Id, DateTimeOffset.FromUnixTimeMilliseconds(JsTime.Parse(t)), value.Value, input.NewMeter, serial.Length == 0 ? null : serial), by, ct);
        return saved ? new ReadResult(ReadOutcome.Saved, Preview: preview) : new ReadResult(ReadOutcome.Taken, new Dictionary<string, string> { ["time"] = "taken" });
    }

    /// <summary>The words of the day and the time "now" in the home's zone, for the fields of the form: <c>("2026-12-13", "14:05")</c>.</summary>
    public static (string Date, string Time) Now(long now)
    {
        var f = JsTime.LocalFields(now);
        return ($"{f.Year:0000}-{f.Month0 + 1:00}-{f.Day:00}", $"{f.Hour:00}:{f.Minute:00}");
    }

    /// <summary>Deletes the newest reading of a meter, but only if it is still the one the person was asked about (the card: "Es gibt inzwischen neuere Werte").</summary>
    public static async Task<bool> DeleteLastAsync(IHomeStore store, string meterId, string seen, Guid by, CancellationToken ct)
    {
        if (Meters.All.All(m => m.Id != meterId)) return false;
        var last = await store.LastReadingAsync(meterId, ct);
        if (last is null || last.TakenAt.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) != seen) return false;
        return await store.DeleteLastReadingAsync(meterId, by, ct);
    }
}
