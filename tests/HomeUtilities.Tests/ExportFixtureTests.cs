using System.Text.Json.Nodes;
using HomeUtilities.Data.Import;
using HomeUtilities.Logic;

namespace HomeUtilities.Tests;

/// <summary>The made-up export file is what the golden file says (so a change of the golden file shows here until the file is made again), and the reader checks what it reads.</summary>
public class ExportFixtureTests
{
    [Fact]
    public void The_made_up_file_is_made_from_the_golden_data()
    {
        var file = ExportFixture.Read();
        Assert.Equal(GoldenFile.Readings.Keys.Order(), file.Readings.Keys.Order());
        foreach (var (meter, readings) in GoldenFile.Readings)
        {
            Assert.Equal(readings.Select(r => (r.Ms, r.V, r.Neu)), file.Readings[meter].Select(r => (r.Ms, r.V, r.Neu)));
        }
        Assert.Equal("AB 12", file.Readings["strom"][0].Serial);
        Assert.Equal(GoldenFile.SensorHours.Keys.Order(), file.Sensors.Keys.Order());
        foreach (var (id, rows) in GoldenFile.SensorHours)
            Assert.Equal(rows.Select(r => (r.Start, r.Change)), file.Sensors[id].Select(p => (p.Start, p.Change)));
        Assert.True(JsonNode.DeepEquals(GoldenFile.Config, file.Config));
        foreach (var year in new[] { "2025", "2026", "2027" })
            foreach (var (id, rows) in GoldenFile.Root["years"]![year]!["rows"]!["days"]!.AsObject())
            {
                var have = file.Days[id].ToDictionary(p => p.Start, p => p.Change);
                foreach (var row in rows!.AsArray())
                    Assert.True(Math.Abs(have[row![0]!.GetValue<long>()] - row[1]!.GetValue<decimal>()) <= 0.000001m, $"{id} {year}");
            }
    }

    [Fact]
    public void The_file_is_checked_when_it_is_read()
    {
        Assert.Equal("not_json", ImportFile.Parse("not json"u8).Error!.Code);
        Assert.Equal("wrong_format", ImportFile.Parse("""{"format":"other","version":1}"""u8).Error!.Code);
        Assert.Equal("version", ImportFile.Parse("""{"format":"home-utilities-export","version":2}"""u8).Error!.Code);
        Assert.Equal("unknown_meter", ImportFile.Parse("""{"format":"home-utilities-export","version":1,"readings":{"gas":[]}}"""u8).Error!.Code);
        Assert.Equal("bad_reading", ImportFile.Parse("""{"format":"home-utilities-export","version":1,"readings":{"strom":[{"t":"yesterday","v":1}]}}"""u8).Error!.Code);
        Assert.Equal("bad_points", ImportFile.Parse("""{"format":"home-utilities-export","version":1,"sensors":{"sensor.a":[[1000,1]]}}"""u8).Error!.Code);
        // a time without an offset is local time in Berlin, as the cards read it
        var local = ImportFile.Parse("""{"format":"home-utilities-export","version":1,"readings":{"strom":[{"t":"2026-01-01T12:00:00","v":1}]}}"""u8).Value;
        Assert.Equal("2026-01-01T11:00:00.000Z", local.Readings["strom"][0].T);
    }
}
