using System.Text.Json.Nodes;
using Neapnote.Core.Backup;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.Backup;

public class BackupValidatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly FakeClock Clock = new(Now);

    private static Entry NoteEntry(string text = "hello") =>
        Entry.Create(new DateOnly(2026, 11, 1), new NotePayload { Text = text }, Clock);

    private static BackupContent Content(IEnumerable<Entry>? entries = null,
        Dictionary<string, string>? settings = null) =>
        BackupDocument.Create(Now, "1.0", entries ?? [NoteEntry()], settings ?? [], includeWallpaper: true);

    [Fact]
    public void Document_roundtrips_through_json_and_validation()
    {
        var entry = NoteEntry("kept");
        var json = BackupDocument.Serialize(Content([entry], new() { ["app.preferences"] = "{}" }));

        var data = BackupValidator.Validate(BackupDocument.Deserialize(json));

        var restored = Assert.Single(data.Entries);
        Assert.Equal(entry, restored);
        Assert.Equal("{}", data.Settings["app.preferences"]);
    }

    [Fact]
    public void Preview_reports_period_counts_and_wallpaper()
    {
        var crash = Entry.Create(new DateOnly(2026, 10, 20),
            new CrashPayload { StartUtc = Now.AddDays(-13), Severity = 5 }, Clock);
        var data = BackupValidator.Validate(Content([NoteEntry(), crash],
            new() { ["app.wallpaperImage"] = "AAAA" }));

        var preview = data.Preview();

        Assert.Equal(2, preview.EntryCount);
        Assert.Equal(new DateOnly(2026, 10, 20), preview.FirstDay);
        Assert.Equal(new DateOnly(2026, 11, 1), preview.LastDay);
        Assert.Equal(1, preview.CrashCount);
        Assert.True(preview.HasWallpaperImage);
    }

    [Fact]
    public void Empty_backup_has_an_empty_preview()
    {
        var preview = BackupValidator.Validate(Content([])).Preview();

        Assert.Equal(0, preview.EntryCount);
        Assert.Null(preview.FirstDay);
        Assert.False(preview.HasWallpaperImage);
    }

    [Fact]
    public void Reserved_and_unknown_settings_are_dropped()
    {
        var content = Content() with
        {
            Settings = new Dictionary<string, string>
            {
                ["sys.keyCheck"] = "x",
                ["sys.anything"] = "x",
                ["other"] = "x",
                ["app.modules"] = "[]",
            },
        };

        var data = BackupValidator.Validate(content);

        Assert.Equal(["app.modules"], data.Settings.Keys);
    }

    [Fact]
    public void Export_never_writes_sys_settings_and_leaves_out_the_wallpaper_by_default()
    {
        var settings = new Dictionary<string, string>
        {
            ["sys.keyCheck"] = "x",
            ["app.preferences"] = "{}",
            ["app.wallpaperImage"] = "AAAA",
        };

        var without = BackupDocument.Create(Now, null, [], settings, includeWallpaper: false);
        var with = BackupDocument.Create(Now, null, [], settings, includeWallpaper: true);

        Assert.Equal(["app.preferences"], without.Settings!.Keys);
        Assert.Equal(["app.preferences", "app.wallpaperImage"], with.Settings!.Keys.Order());
    }

    [Fact]
    public void Older_payload_version_is_migrated()
    {
        var node = JsonNode.Parse("""{"sufficient":true}""");
        var content = Content() with
        {
            Entries =
            [
                new BackupEntry(Guid.NewGuid(), "2026-11-01", "hydration", Now, Now, 1, node),
            ],
        };

        var data = BackupValidator.Validate(content);

        var payload = Assert.IsType<HydrationPayload>(Assert.Single(data.Entries).Payload);
        Assert.True(payload.FluidSufficient);
        Assert.True(payload.SaltSufficient);
    }

    [Fact]
    public void Newer_document_version_is_rejected()
    {
        var content = Content() with { FormatVersion = BackupFormat.DocumentVersion + 1 };

        Assert.Equal(BackupFailure.UnsupportedVersion, Fail(content));
    }

    [Fact]
    public void Newer_payload_version_is_rejected()
    {
        var content = Content() with
        {
            Entries = [new BackupEntry(Guid.NewGuid(), "2026-11-01", "note", Now, Now, 99, JsonNode.Parse("{}"))],
        };

        Assert.Equal(BackupFailure.UnsupportedVersion, Fail(content));
    }

    [Fact]
    public void Unknown_json_properties_are_ignored()
    {
        var json = """{"formatVersion":1,"createdUtc":"2026-11-02T10:00:00+00:00","future":{"a":1},"entries":[]}"""u8;

        var data = BackupValidator.Validate(BackupDocument.Deserialize(json));

        Assert.Empty(data.Entries);
    }

    [Fact]
    public void Malformed_json_is_invalid_content_without_quoting_it()
    {
        var ex = Assert.Throws<BackupException>(() => BackupDocument.Deserialize("{\"formatVersion\": SECRET"u8));

        Assert.Equal(BackupFailure.InvalidContent, ex.Failure);
        Assert.DoesNotContain("SECRET", ex.Message);
    }

    public static TheoryData<string, BackupEntry> InvalidEntries()
    {
        var id = Guid.NewGuid();
        var ok = JsonNode.Parse("""{"text":"x"}""");
        return new()
        {
            { "empty id", new BackupEntry(Guid.Empty, "2026-11-01", "note", Now, Now, 1, ok) },
            { "bad day", new BackupEntry(id, "2026-13-01", "note", Now, Now, 1, ok) },
            { "short day", new BackupEntry(id, "2026-1-1", "note", Now, Now, 1, ok) },
            { "no day", new BackupEntry(id, null, "note", Now, Now, 1, ok) },
            { "unknown module", new BackupEntry(id, "2026-11-01", "bogus", Now, Now, 1, ok) },
            { "no module", new BackupEntry(id, "2026-11-01", null, Now, Now, 1, ok) },
            { "non-utc created", new BackupEntry(id, "2026-11-01", "note", Now.ToOffset(TimeSpan.FromHours(2)), Now, 1, ok) },
            { "no payload", new BackupEntry(id, "2026-11-01", "note", Now, Now, 1, null) },
            { "payload version 0", new BackupEntry(id, "2026-11-01", "note", Now, Now, 0, ok) },
            { "wrong payload shape", new BackupEntry(id, "2026-11-01", "note", Now, Now, 1, JsonNode.Parse("[1,2]")) },
            { "out of range field", new BackupEntry(id, "2026-11-01", "energy", Now, Now, 1, JsonNode.Parse("""{"overall":99}""")) },
        };
    }

    [Theory]
    [MemberData(nameof(InvalidEntries))]
    public void Invalid_entry_fails_the_whole_backup(string reason, BackupEntry bad)
    {
        _ = reason;
        var content = Content() with { Entries = [BackupDocument.ToBackupEntry(NoteEntry()), bad] };

        Assert.Equal(BackupFailure.InvalidContent, Fail(content));
    }

    [Fact]
    public void Duplicate_entry_ids_are_rejected()
    {
        var entry = BackupDocument.ToBackupEntry(NoteEntry());
        var content = Content() with { Entries = [entry, entry] };

        Assert.Equal(BackupFailure.InvalidContent, Fail(content));
    }

    [Fact]
    public void Failure_message_does_not_contain_content()
    {
        var bad = new BackupEntry(Guid.NewGuid(), "2026-11-01", "note", Now, Now, 1,
            JsonNode.Parse("""{"text":"SENTINEL-SECRET","unexpected":[1]}"""));
        var content = Content() with { Entries = [bad with { Day = "SENTINEL-DAY" }] };

        var ex = Assert.Throws<BackupException>(() => BackupValidator.Validate(content));

        Assert.DoesNotContain("SENTINEL", ex.Message);
    }

    [Fact]
    public void Oversized_setting_is_rejected()
    {
        var content = Content() with
        {
            Settings = new Dictionary<string, string>
            {
                ["app.wallpaperImage"] = new string('a', BackupFormat.MaxSettingChars + 1),
            },
        };

        Assert.Equal(BackupFailure.InvalidContent, Fail(content));
    }

    private static BackupFailure Fail(BackupContent content) =>
        Assert.Throws<BackupException>(() => BackupValidator.Validate(content)).Failure;

    private static Entry Crash(int daysAgo, bool ongoing) =>
        Entry.Create(DateOnly.FromDateTime(Now.AddDays(-daysAgo).UtcDateTime),
            new CrashPayload { StartUtc = Now.AddDays(-daysAgo), EndUtc = ongoing ? null : Now.AddDays(-daysAgo + 1) }, Clock);

    [Fact]
    public void One_ongoing_crash_is_valid()
    {
        var data = BackupValidator.Validate(Content([Crash(10, ongoing: false), Crash(5, ongoing: false), Crash(2, ongoing: true)]));

        Assert.Equal(3, data.Entries.Count);
    }

    [Fact]
    public void Two_ongoing_crashes_are_invalid()
    {
        var ex = Assert.Throws<BackupException>(() =>
            BackupValidator.Validate(Content([Crash(5, ongoing: true), Crash(2, ongoing: true)])));

        Assert.Equal(BackupFailure.InvalidContent, ex.Failure);
    }
}
