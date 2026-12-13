using System.Text.Json;
using Base.Core;

namespace HomeUtilities.Logic;

/// <summary>What the AI read from a meter photo: the value (null when not readable), the meter number (empty when none) and the kind (<c>warm</c>, <c>kalt</c>, <c>waerme</c>, <c>strom</c> or empty).</summary>
public sealed record MeterRead(decimal? Value, string Serial, string Kind);

/// <summary>Reading a meter photo, the pure part: the prompt, the answer and the guess of the meter. Ports <c>readPhoto</c> and <c>guess</c> of <c>www/reading-card.js</c> (ha-zaehler).</summary>
public static class MeterPhoto
{
    /// <summary>The instructions for the AI, word for word those of the Home Assistant card (German, as the AI reads them best).</summary>
    public const string Prompt =
        "Das Foto zeigt einen Zaehler: Wasserzaehler, Waermezaehler oder Stromzaehler. Rate nicht: Was nicht lesbar ist, bleibt leer. "
        + "WASSERZAEHLER: Stand in Kubikmetern; schwarze Ziffern sind ganze Kubikmeter, rote Ziffern oder Zeiger sind Nachkommastellen "
        + "(meist 5 schwarze und 3 rote Ziffern; bei einer halb gedrehten letzten Ziffer die kleinere). Zaehlernummer: 10-stellig auf Zifferblatt "
        + "oder Gehaeuse. Roter Punkt oder Ring = art warm, blauer = art kalt. "
        + "WAERMEZAEHLER (kleines Digitaldisplay, z.B. Allmess): art waerme. Stand nur, wenn das Display kWh zeigt; zeigt es m3 oder lauter "
        + "Achten, bleibt der Stand leer. Zaehlernummer: 8-stellige Zahl unter dem Display. "
        + "STROMZAEHLER (Rollenzaehlwerk oder Display mit kWh): art strom. Schwarze Ziffern sind ganze kWh, die Ziffer im roten Feld ist die "
        + "Nachkommastelle (bei halb gedrehter Ziffer die kleinere). Zaehlernummer: die Nummer auf dem eigenen Schild des Netzbetreibers unterhalb der technischen Angaben "
        + "(z.B. 1 234 567 unter dem Namen des Werks); die Herstellernummer hinter \"Nr.\" ist es NICHT. "
        + "Nummern auf einem aufgesetzten Funkmodul (z.B. Itron mit Strichcode) sind NIE die Zaehlernummer.";

    /// <summary>The shape asked for, appended to <see cref="Prompt"/> for an AI that has no structured output: a JSON object with three text fields.</summary>
    public const string Shape =
        "Antworte nur mit einem JSON-Objekt mit genau diesen Feldern: "
        + "\"stand\" (Zaehlerstand mit Punkt als Dezimaltrenner und ohne Einheit, z.B. 123.456), "
        + "\"zaehlernummer\" (Zaehlernummer ohne Beschreibung), "
        + "\"art\" (warm, kalt, waerme, strom oder leer). Ein Feld, das nicht lesbar ist, bleibt ein leerer Text.";

    /// <summary>The system text to send: instructions and shape.</summary>
    public static string System => Prompt + " " + Shape;

    /// <summary>Reads the AI's answer: a JSON object, bare or inside a fence (three backticks, optionally <c>json</c>), or with text around it. Not usable gives <c>photo.bad_answer</c>.</summary>
    public static Result<MeterRead> Parse(string? answer)
    {
        var bad = Error.Invalid("photo.bad_answer", "The AI's answer is not a reading.");
        var text = answer ?? "";
        var from = text.IndexOf('{', StringComparison.Ordinal);
        var to = text.LastIndexOf('}');
        if (from < 0 || to < from) return bad;
        JsonDocument doc;
        try { doc = JsonDocument.Parse(text[from..(to + 1)]); }
        catch (JsonException) { return bad; }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return bad;
            var value = Checks.ParseValue(Field(doc.RootElement, "stand"));
            var kind = Field(doc.RootElement, "art").ToLowerInvariant();
            return new MeterRead(value, Field(doc.RootElement, "zaehlernummer"), kind);
        }
    }

    // Read as JSON.parse does: a repeated name is not an error, the last one counts. Text and numbers and true/false count, anything else is empty.
    private static string Field(JsonElement obj, string name)
    {
        JsonElement? found = null;
        foreach (var p in obj.EnumerateObject())
            if (p.Name == name) found = p.Value;
        return found switch
        {
            { ValueKind: JsonValueKind.String } v => v.GetString()!.Trim(),
            { ValueKind: JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False } v => v.GetRawText().Trim(),
            _ => "",
        };
    }

    /// <summary>The meter this photo is most likely of, or "" when unsure. A meter number seen on an earlier reading comes first; then the kind (warm to bad_warm, kalt to bad_kalt, waerme, strom).</summary>
    /// <param name="knownSerials">The meter number of earlier readings, each with the id of its meter.</param>
    public static string Guess(string? serial, string? kind, IEnumerable<(string MeterId, string Serial)> knownSerials)
    {
        var nr = Checks.NormSerial(serial);
        if (nr.Length > 0)
            foreach (var (meterId, s) in knownSerials)
                if (Checks.NormSerial(s) == nr) return meterId;
        // By kind only when exactly one meter has it: "kalt" is the bath and the cellar, so it is no guess (reading-card.js, guess).
        var k = (kind ?? "").Trim().ToLowerInvariant();
        var of = k.Length == 0 ? [] : Meters.All.Where(m => m.Kind == k).ToList();
        return of.Count == 1 ? of[0].Id : "";
    }
}
