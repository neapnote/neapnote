using Neapnote.Core.Backup;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Microsoft.Extensions.Logging;
using Neapnote.Data.Backup;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Backup;

/// <summary>Merging only adds: nothing stored on the device changes.</summary>
public sealed class BackupMergeTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2026, 10, 1);

    private readonly CapturingLoggerFactory _logs = new();
    private readonly List<OpenDatabase> _databases = [];
    private readonly FakeClock _clock = new(Now);

    public void Dispose()
    {
        foreach (var db in _databases)
        {
            db.Dispose();
        }
    }

    private async Task<(OpenDatabase Db, BackupService Service)> CreateAsync()
    {
        var db = await OpenDatabase.CreateAsync(_logs);
        _databases.Add(db);
        var safetyCopy = new RestoreSafetyCopy(db.Database, new NeapnoteDatabaseOptions(db.File.Path), _clock,
            _logs.CreateLogger<RestoreSafetyCopy>());
        var service = new BackupService(db.Database, db.Entries, db.Settings, db.HealthSamples, db.HealthDays,
            new BackupFile(_logs.CreateLogger<BackupFile>()), safetyCopy, _clock, _logs.CreateLogger<BackupService>(), db.Changes);
        return (db, service);
    }

    private Entry Note(string text, DateOnly day) => Entry.Create(day, new NotePayload { Text = text }, _clock);

    private static MergePlan Plan(IReadOnlyList<Entry> entries, Dictionary<string, string>? settings = null) =>
        new(entries, settings ?? [], new MergeSummary(entries.Count, 0, 0, 0, 0, 0, 0, 0), DeviceHasData: true);

    [Fact]
    public async Task Device_entries_list_readable_and_unreadable_entries_and_the_picture()
    {
        var (db, service) = await CreateAsync();
        var readable = Note("readable", Day);
        var broken = Note("broken", Day.AddDays(1));
        await db.Entries.SaveAsync(readable);
        await db.Entries.SaveAsync(broken);
        await db.FlipCiphertextByteAsync(broken.Id);
        await db.Settings.SetAsync(BackupFormat.WallpaperSettingKey, "picture");

        var device = await service.ReadDeviceEntriesAsync([]);

        Assert.Equal(readable.Id, Assert.Single(device.Entries).Id);
        Assert.Equal(new StoredEntryKey(broken.Id, broken.Day, ModuleId.Note), Assert.Single(device.Unreadable));
        Assert.True(device.HasWallpaperImage);
    }

    [Fact]
    public async Task Merge_adds_entries_and_tags_and_keeps_everything_on_the_device()
    {
        var (db, service) = await CreateAsync();
        var kept = Note("kept", Day);
        await db.Entries.SaveAsync(kept);
        await db.Settings.SetAsync("app.preferences", "device-preferences");
        await db.Settings.SetAsync("app.modules", "device-modules");
        var added = Note("added", Day.AddDays(-1));
        const string tags = "[{\"id\":\"c:11111111111111111111111111111111\",\"module\":\"nutrition\",\"fieldKey\":\"tags\",\"label\":\"Oat\"}]";

        var result = await service.MergeAsync(Plan([added], new()
        {
            [BackupFormat.CustomTagsSettingKey] = tags,
            ["app.preferences"] = "file-preferences",
        }));

        Assert.Equal(new MergeResult(1, 1), result);
        var all = await db.Entries.GetModuleAsync(ModuleId.Note);
        Assert.Equal(["added", "kept"], all.Entries.Select(e => ((NotePayload)e.Payload).Text).Order());
        Assert.Equal(tags, await db.Settings.GetAsync(BackupFormat.CustomTagsSettingKey));
        Assert.Equal("device-preferences", await db.Settings.GetAsync("app.preferences"));
        Assert.Equal("device-modules", await db.Settings.GetAsync("app.modules"));
    }

    [Fact]
    public async Task Merge_reports_a_change_of_the_entries()
    {
        var (db, service) = await CreateAsync();
        var before = db.Changes.Version;

        await service.MergeAsync(Plan([Note("added", Day)]));

        Assert.NotEqual(before, db.Changes.Version);
    }

    [Fact]
    public async Task Merge_copies_the_database_aside_first()
    {
        var (db, service) = await CreateAsync();
        await db.Entries.SaveAsync(Note("kept", Day));

        await service.MergeAsync(Plan([Note("added", Day.AddDays(-1))]));

        var copies = Directory.GetDirectories(Path.Combine(db.File.DirectoryPath, "unreadable"));
        Assert.EndsWith("-restore", Assert.Single(copies));
    }

    [Fact]
    public async Task An_entry_stored_in_the_meantime_rolls_the_whole_merge_back()
    {
        var (db, service) = await CreateAsync();
        var stored = Note("device", Day);
        await db.Entries.SaveAsync(stored);
        var fresh = Note("fresh", Day.AddDays(-2));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.MergeAsync(Plan([fresh, stored with { Payload = new NotePayload { Text = "file" } }])));

        var all = await db.Entries.GetModuleAsync(ModuleId.Note);
        Assert.Equal("device", ((NotePayload)Assert.Single(all.Entries).Payload).Text);
    }

    [Fact]
    public async Task A_failure_in_the_middle_changes_nothing()
    {
        var (db, service) = await CreateAsync();
        await db.Entries.SaveAsync(Note("kept", Day));
        await db.ExecuteAsync("""
            CREATE TRIGGER fail_crash BEFORE INSERT ON entries WHEN NEW.module = 'crash'
            BEGIN SELECT RAISE(ABORT, 'forced'); END;
            """);
        var crash = Entry.Create(Day.AddDays(-1),
            new CrashPayload { StartUtc = Now.AddDays(-30), EndUtc = Now.AddDays(-29) }, _clock);

        await Assert.ThrowsAnyAsync<Exception>(() => service.MergeAsync(Plan(
            [Note("first", Day.AddDays(-3)), crash],
            new() { [BackupFormat.CustomTagsSettingKey] = "[]" })));

        Assert.Single((await db.Entries.GetModuleAsync(ModuleId.Note)).Entries);
        Assert.Null(await db.Settings.GetAsync(BackupFormat.CustomTagsSettingKey));
    }

    [Fact]
    public async Task Merge_never_writes_reserved_settings_preferences_or_modules()
    {
        var (db, service) = await CreateAsync();

        var result = await service.MergeAsync(Plan([], new()
        {
            ["sys.keyCheck"] = "evil",
            ["app.modules"] = "file",
            ["app.preferences"] = "file",
        }));

        Assert.Equal(0, result.SettingsWritten);
        Assert.Null(await db.Settings.GetAsync("app.modules"));
        Assert.Null(await db.Settings.GetAsync("app.preferences"));
    }

    [Fact]
    public async Task Logs_contain_no_health_data()
    {
        var (_, service) = await CreateAsync();
        await service.MergeAsync(Plan(Sentinels.Entries(_clock)));
        await service.ReadDeviceEntriesAsync([]);

        Assert.All(_logs.Logs, log =>
        {
            Assert.Null(log.Exception);
            Assert.All(Sentinels.All, secret => Assert.DoesNotContain(secret, log.Message));
        });
    }
}
