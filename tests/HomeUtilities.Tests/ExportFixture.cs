using HomeUtilities.Data.Import;

namespace HomeUtilities.Tests;

/// <summary>
/// The made-up export file (docs/IMPORT-FORMAT.md): <c>Fixtures/export.made-up.json</c>, made from the inputs of <c>Golden/golden.json</c> by <c>Fixtures/make-export.py</c>: its readings, its settings and its sensor hours; the day rows stand in for
/// Home Assistant's own and are the rows the JavaScript of the cards calculated. All data is made up (C-06).
/// </summary>
internal static class ExportFixture
{
    public static byte[] Bytes() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "export.made-up.json"));

    public static ImportFile File() => ImportFile.Parse(Bytes()).Value;
}
