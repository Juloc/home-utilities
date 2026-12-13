using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Base.Accounts;
using Base.Service;
using HomeUtilities.Data.Import;
using HomeUtilities.Logic;
using HomeUtilities.Service;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace HomeUtilities.Tests;

/// <summary>The pure rules of the import (plan and row check) and the page /import on a real database: what protects the data (TEST-01).</summary>
public class ImportTests
{
    private static readonly Guid By = Guid.Parse("00000000-0000-7000-8000-0000000000b1");

    // ---- the rules

    private static ImportFile File1(params (string Meter, string T, decimal V)[] readings) => new()
    {
        Readings = readings.GroupBy(r => r.Meter).ToDictionary(g => g.Key, g => g.Select(r => new ImportReading(JsTime.Iso(JsTime.Parse(r.T)), r.V)).ToList()),
    };

    private static StoredRow Stored(string meter, string t, decimal v, string source) => new(Guid.NewGuid(), meter, JsTime.Parse(t), v, false, null, source);

    private static ImportState State(IEnumerable<StoredRow>? rows = null, IEnumerable<(string, string)>? deleted = null) =>
        new([.. rows ?? []], (deleted ?? []).Select(d => (d.Item1, JsTime.Parse(d.Item2))).ToHashSet(), null, new RowSet());

    [Fact]
    public void A_hand_reading_close_to_an_imported_one_is_a_duplicate_and_goes()
    {
        var file = File1(("strom", "2026-03-01T10:00:00Z", 100m));
        var near = Stored("strom", "2026-03-01T11:59:00Z", 100.001m, "hand");          // 119 minutes, 0.001 apart: duplicate
        var photo = Stored("strom", "2026-03-01T09:30:00Z", 100m, "photo");             // also within two hours
        var late = Stored("strom", "2026-03-01T12:00:00Z", 100m, "hand");               // exactly two hours: kept
        var far = Stored("strom", "2026-03-01T10:30:00Z", 100.002m, "hand");            // value too far: kept
        var other = Stored("keller", "2026-03-01T10:30:00Z", 100m, "hand");             // another meter: kept
        var plan = ImportPlan.Make(file, State([near, photo, late, far, other]));

        Assert.Equal(new[] { near.Id, photo.Id }.Order(), plan.Deletes.Order());
        Assert.Single(plan.Inserts);
        Assert.Equal(2, plan.Meters.Single().Replaced);
    }

    [Fact]
    public void A_hand_reading_at_exactly_the_time_of_an_imported_one_stays_and_the_import_skips_it()
    {
        var file = File1(("strom", "2026-03-01T10:00:00Z", 100m));
        var plan = ImportPlan.Make(file, State([Stored("strom", "2026-03-01T10:00:00Z", 100m, "hand"), Stored("strom", "2026-03-01T10:30:00Z", 100m, "hand")]));
        Assert.Empty(plan.Inserts);
        Assert.Empty(plan.Deletes);          // the file's reading is skipped for the one at its time, so the near one is no duplicate of an imported reading
        Assert.Equal(1, plan.Meters.Single().AlreadyThere);
    }

    [Fact]
    public void A_reading_deleted_in_the_app_is_skipped_and_two_in_the_file_at_one_time_count_once()
    {
        var file = File1(("strom", "2026-03-01T10:00:00Z", 100m), ("strom", "2026-03-02T10:00:00Z", 110m), ("strom", "2026-03-02T10:00:00Z", 111m));
        var plan = ImportPlan.Make(file, State(deleted: [("strom", "2026-03-01T10:00:00Z")]));
        Assert.Equal([110m], plan.Inserts.Select(i => i.Value));
        var m = plan.Meters.Single();
        Assert.Equal((1, 1), (m.SkippedDeleted, m.FileDuplicates));
    }

    [Fact]
    public void An_earlier_import_is_replaced_by_the_file_and_a_meter_the_file_does_not_name_is_left_alone()
    {
        var file = File1(("strom", "2026-03-01T10:00:00Z", 100m), ("strom", "2026-03-02T10:00:00Z", 120m));
        var same = Stored("strom", "2026-03-01T10:00:00Z", 100m, "import");
        var changed = Stored("strom", "2026-03-02T10:00:00Z", 110m, "import");
        var gone = Stored("strom", "2026-03-03T10:00:00Z", 130m, "import");
        var untouched = Stored("keller", "2026-03-03T10:00:00Z", 5m, "import");
        var plan = ImportPlan.Make(file, State([same, changed, gone, untouched]));
        Assert.Empty(plan.Inserts);
        Assert.Equal([changed.Id], plan.Changes.Select(c => c.Id));
        Assert.Equal([gone.Id], plan.Deletes);
    }

    // ---- the row check

    [Fact]
    public void The_row_check_of_the_made_up_file_finds_nothing_and_lists_a_changed_day_row()
    {
        var file = ExportFixture.Read();
        var plan = ImportPlan.Make(file, State());
        var hours = plan.SensorHoursAfter(new RowSet());
        var readings = plan.ReadingsAfter(State());
        var clean = RowCheck.Run(file.Config, readings, hours, file.Days);
        Assert.Null(clean.Skipped);
        Assert.True(clean.Totals > 10);
        Assert.Empty(clean.Differences);

        var days = file.Days.ToDictionary(k => k.Key, k => k.Value.ToList());
        var first = days["zaehler:waerme"][0];
        days["zaehler:waerme"][0] = first with { Change = first.Change + 5m };
        var wrong = RowCheck.Run(file.Config, readings, hours, days);
        var diff = Assert.Single(wrong.Differences);
        Assert.Equal("zaehler:waerme", diff.Id);
        Assert.Equal(JsTime.LocalYear(first.Start), diff.Year);
        Assert.Equal(-5m, Math.Round(diff.Difference, 4));
    }

    // ---- the page and the database


    private static async Task<Guid> PersonAsync(AppKit kit, string name, string role) => (await kit.AddPersonAsync(name, role)).Id;

    /// <summary>Collects what the server logs as an error while a test runs, so a 500 says why in the failure message.</summary>
    private sealed class Errors : ILoggerProvider
    {
        public List<string> Seen { get; } = [];
        public ILogger CreateLogger(string categoryName) => new Sink(Seen);
        public void Dispose() { }
        private sealed class Sink(List<string> seen) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (logLevel >= LogLevel.Warning) lock (seen) seen.Add(exception?.ToString() ?? formatter(state, null));
            }
        }
        private static string Clip(string text) => text.Length <= 3000 ? text : text[..3000];
        public override string ToString() { lock (Seen) return Clip(string.Join("\n---\n", Seen)); }
    }

    private sealed record Who(Guid Id, string Token, string Form);

    private static async Task<Who> SignedInAsync(AppKit kit, string name, string role)
    {
        var (id, token) = await kit.AddPersonAsync(name, role);
        var data = kit.App.Services.GetRequiredService<NpgsqlDataSource>();
        var form = (await Base.Data.Db.QueryAsync(data, "select form_token from sessions where user_id = $1", r => r.GetString(0), default, id))[0];
        return new Who(id, token, form);
    }

    private static HttpRequestMessage Post(AppKit kit, Who who, HttpContent body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/import") { Content = body };
        request.Headers.Add("Cookie", Cookies.SessionName(new AppId(HomeUtilitiesHost.AppIdValue), https: false) + "=" + who.Token);
        request.Headers.Add("Origin", "http://localhost");
        return request;
    }

    private static MultipartFormDataContent Upload(Who who, byte[] file)
    {
        var form = new MultipartFormDataContent { { new StringContent(who.Form), "_token" } };
        var part = new ByteArrayContent(file);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        form.Add(part, "file", "export.json");
        return form;
    }

    private static FormUrlEncodedContent Press(Who who, Guid pending, string action) =>
        new([new("_token", who.Form), new("p", pending.ToString()), new("do", action), new(StepUpRule.ButtonField, "import.apply")]);

    private static async Task<Guid> UploadAsync(AppKit kit, Who who, byte[]? file = null)
    {
        var response = await kit.Client.SendAsync(Post(kit, who, Upload(who, file ?? ExportFixture.Bytes())));
        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        Assert.StartsWith("/import?p=", location);
        return Guid.Parse(location["/import?p=".Length..]);
    }

    private static async Task<string> SnapshotAsync(AppKit kit)
    {
        var data = kit.App.Services.GetRequiredService<NpgsqlDataSource>();
        async Task<string> Join(string sql) => string.Join('|', await Base.Data.Db.QueryAsync(data, sql, r => string.Join(',', Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? "-" : Convert.ToString(r.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))), default));
        return string.Join('\n',
            await Join("select id, meter_id, taken_at, value, new_meter, serial, source from reading order by meter_id, taken_at"),
            await Join("select statistic_id, count(*), sum(change), min(start), max(start) from sensor_hour group by statistic_id order by 1"),
            await Join("select doc::text from home_config"),
            await Join("select count(*) from home_config_history"));
    }

    [Fact]
    public async Task Importing_the_made_up_file_twice_gives_the_same_database()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await SignedInAsync(kit, "Owner", "admin");

        var errors = new Errors();
        kit.App.Services.GetRequiredService<ILoggerFactory>().AddProvider(errors);
        var first = await UploadAsync(kit, owner);
        var page = await kit.Client.SendAsync(kit.Get("/import?p=" + first, owner.Token));
        Assert.True(page.StatusCode == HttpStatusCode.OK, page.StatusCode + " " + errors);
        var apply = await kit.Client.SendAsync(Post(kit, owner, Press(owner, first, "apply")));
        Assert.True(apply.StatusCode == HttpStatusCode.SeeOther, apply.StatusCode + " " + errors);
        Assert.Equal("/import", apply.Headers.Location!.OriginalString);
        var once = await SnapshotAsync(kit);

        var readings = GoldenFile.Readings.Values.Sum(l => l.Count);
        Assert.Equal(readings, await HomeStoreTests.Count(kit, "select count(*) from reading where source = 'import'"));
        Assert.Equal(GoldenFile.SensorHours.Values.Sum(l => l.Count), await HomeStoreTests.Count(kit, "select count(*) from sensor_hour"));
        Assert.Equal(1, await HomeStoreTests.Count(kit, "select count(*) from home_config"));
        Assert.Equal(0, await HomeStoreTests.Count(kit, "select count(*) from import_pending"));          // gone after "Übernehmen"
        // what the store gives is what the logic needs: the year figures of the golden file come out of it
        var store = kit.App.Services.GetRequiredService<IHomeStore>();
        var rows = Rows.ForYear(2026, await store.ConfigAsync(), await store.ReadingsAsync(), await store.SensorHoursAsync());
        Assert.Equal(Rows.ForYear(2026, GoldenFile.Config, GoldenFile.Readings, GoldenFile.SensorHours).Days.Count, rows.Days.Count);

        var second = await UploadAsync(kit, owner);
        await kit.Client.SendAsync(Post(kit, owner, Press(owner, second, "apply")));
        Assert.Equal(once, await SnapshotAsync(kit));          // the same ids, values, hours and settings; no new history line
    }

    [Fact]
    public async Task A_reading_deleted_in_the_app_is_not_brought_back_by_the_import()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await SignedInAsync(kit, "Owner", "admin");
        await kit.Client.SendAsync(Post(kit, owner, Press(owner, await UploadAsync(kit, owner), "apply")));
        var store = kit.App.Services.GetRequiredService<IHomeStore>();
        var last = (await store.LastReadingAsync("strom"))!;
        Assert.True(await store.DeleteLastReadingAsync("strom", owner.Id));

        await kit.Client.SendAsync(Post(kit, owner, Press(owner, await UploadAsync(kit, owner), "apply")));
        var readings = await store.ReadingsAsync();
        Assert.DoesNotContain(readings["strom"], r => r.Ms == last.TakenAt.ToUnixTimeMilliseconds());
        Assert.Equal(GoldenFile.Readings["strom"].Count - 1, readings["strom"].Count);
        Assert.Equal(1, await HomeStoreTests.Count(kit, "select count(*) from reading_deleted"));
    }

    [Fact]
    public async Task A_pending_file_is_only_its_owners_and_expires_after_an_hour()
    {
        await using var kit = await AppKit.StartAsync();
        var owner = await SignedInAsync(kit, "Owner", "admin");
        var other = await SignedInAsync(kit, "Other", "admin");
        var pending = await UploadAsync(kit, owner);
        var data = kit.App.Services.GetRequiredService<NpgsqlDataSource>();

        // another administrator neither sees the preview nor applies it, and the file stays
        var seen = await (await kit.Client.SendAsync(kit.Get("/import?p=" + pending, other.Token))).Content.ReadAsStringAsync();
        Assert.DoesNotContain("zaehler:waerme", seen);
        var foreign = await kit.Client.SendAsync(Post(kit, other, Press(other, pending, "apply")));
        Assert.Equal("/import?gone=1", foreign.Headers.Location!.OriginalString);
        Assert.Equal(0, await HomeStoreTests.Count(kit, "select count(*) from reading"));
        Assert.Equal(1, await HomeStoreTests.Count(kit, "select count(*) from import_pending"));
        // nor can the other cancel it
        await kit.Client.SendAsync(Post(kit, other, Press(other, pending, "cancel")));
        Assert.Equal(1, await HomeStoreTests.Count(kit, "select count(*) from import_pending"));

        // after an hour not even the owner can
        await Base.Data.Db.ExecAsync(data, "update import_pending set created_at = now() - interval '61 minutes'", default);
        var late = await kit.Client.SendAsync(Post(kit, owner, Press(owner, pending, "apply")));
        Assert.Equal("/import?gone=1", late.Headers.Location!.OriginalString);
        Assert.Equal(0, await HomeStoreTests.Count(kit, "select count(*) from reading"));

        // a new upload clears what expired; cancelling drops the file
        var fresh = await UploadAsync(kit, owner);
        Assert.Equal(1, await HomeStoreTests.Count(kit, "select count(*) from import_pending"));
        await kit.Client.SendAsync(Post(kit, owner, Press(owner, fresh, "cancel")));
        Assert.Equal(0, await HomeStoreTests.Count(kit, "select count(*) from import_pending"));
    }

    [Fact]
    public async Task The_import_is_refused_without_the_permission_for_the_settings()
    {
        await using var kit = await AppKit.StartAsync();
        var member = await SignedInAsync(kit, "Member", "member");
        var admin = await SignedInAsync(kit, "Owner", "admin");

        Assert.Equal(HttpStatusCode.Forbidden, (await kit.Client.SendAsync(kit.Get("/import", member.Token))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await kit.Client.SendAsync(kit.Get("/import", admin.Token))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await kit.Client.SendAsync(Post(kit, member, Upload(member, ExportFixture.Bytes())))).StatusCode);
        Assert.Equal(0, await HomeStoreTests.Count(kit, "select count(*) from import_pending"));
    }
}
