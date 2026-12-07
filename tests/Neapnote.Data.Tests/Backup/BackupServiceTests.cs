using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Neapnote.Core.Backup;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Data.Backup;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Backup;

public sealed class BackupServiceTests : IDisposable
{
    private const string Passphrase = "correct-horse-battery-staple";
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);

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

    private async Task<(OpenDatabase Db, BackupService Service)> CreateAsync(
        Func<OpenDatabase, RestoreSafetyCopy>? safetyCopy = null)
    {
        var db = await OpenDatabase.CreateAsync(_logs);
        _databases.Add(db);
        var service = new BackupService(db.Database, db.Entries, db.Settings, db.HealthSamples, db.HealthDays,
            new BackupFile(_logs.CreateLogger<BackupFile>()), safetyCopy?.Invoke(db) ?? SafetyCopy(db), _clock,
            _logs.CreateLogger<BackupService>(), db.Changes);
        return (db, service);
    }

    private RestoreSafetyCopy SafetyCopy(OpenDatabase db) =>
        new(db.Database, new NeapnoteDatabaseOptions(db.File.Path), _clock, _logs.CreateLogger<RestoreSafetyCopy>());

    private static async Task<long> CountAsync(OpenDatabase db, string sql)
    {
        await using var connection = await db.File.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static List<string> Describe(IEnumerable<Entry> entries) =>
        entries.OrderBy(e => e.Id).Select(e =>
            $"{e.Id}|{e.Day:yyyy-MM-dd}|{e.CreatedUtc:O}|{e.UpdatedUtc:O}|{System.Text.Encoding.UTF8.GetString(PayloadSerializer.Serialize(e.Payload).Utf8Json)}").ToList();

    private async Task SeedAsync(OpenDatabase db)
    {
        foreach (var entry in Sentinels.Entries(_clock))
        {
            await db.Entries.SaveAsync(entry);
        }

        await db.Settings.SetAsync("app.preferences", Sentinels.SettingValue);
        await db.Settings.SetAsync("app.customTags", "[]");
    }

    [Fact]
    public async Task Backup_of_one_device_restores_everything_on_a_fresh_device_with_another_key()
    {
        var (source, sourceService) = await CreateAsync();
        await SeedAsync(source);
        await source.Settings.SetAsync("app.wallpaperImage", "AAAA");
        var (target, targetService) = await CreateAsync();

        var export = await sourceService.ExportAsync(Passphrase, includeWallpaper: true);
        var data = await targetService.OpenAsync(export.File, Passphrase);
        var result = await targetService.ReplaceAsync(data);

        Assert.Equal(3, export.EntryCount);
        Assert.Equal(0, export.SkippedCount);
        Assert.Equal(new RestoreResult(3, 3), result);
        var restored = await target.Entries.GetRangeAsync(Sentinels.Day, Sentinels.Day);
        Assert.Equal(0, restored.SkippedCount);
        Assert.Equal(
            Describe((await source.Entries.GetRangeAsync(Sentinels.Day, Sentinels.Day)).Entries),
            Describe(restored.Entries));
        Assert.Equal(Sentinels.SettingValue, await target.Settings.GetAsync("app.preferences"));
        Assert.Equal("AAAA", await target.Settings.GetAsync("app.wallpaperImage"));
    }

    [Fact]
    public async Task Replacing_reports_a_change_of_the_entries()
    {
        var (source, sourceService) = await CreateAsync();
        await SeedAsync(source);
        var (target, targetService) = await CreateAsync();
        var data = await targetService.OpenAsync((await sourceService.ExportAsync(Passphrase, false)).File, Passphrase);
        var before = target.Changes.Version;

        await targetService.ReplaceAsync(data);

        Assert.NotEqual(before, target.Changes.Version);
    }

    [Fact]
    public async Task Export_leaves_out_the_picture_unless_asked()
    {
        var (db, service) = await CreateAsync();
        await SeedAsync(db);
        await db.Settings.SetAsync("app.wallpaperImage", "AAAA");

        var without = await service.OpenAsync((await service.ExportAsync(Passphrase, includeWallpaper: false)).File, Passphrase);
        var with = await service.OpenAsync((await service.ExportAsync(Passphrase, includeWallpaper: true)).File, Passphrase);

        Assert.False(without.Preview().HasWallpaperImage);
        Assert.True(with.Preview().HasWallpaperImage);
    }

    [Fact]
    public async Task Export_never_contains_reserved_settings()
    {
        var (db, service) = await CreateAsync();
        await SeedAsync(db);

        var data = await service.OpenAsync((await service.ExportAsync(Passphrase, includeWallpaper: true)).File, Passphrase);

        Assert.DoesNotContain(data.Settings.Keys, k => k.StartsWith("sys.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Export_reports_unreadable_records_it_had_to_leave_out()
    {
        var (db, service) = await CreateAsync();
        await SeedAsync(db);
        var victim = Sentinels.Entries(_clock)[0];
        await db.Entries.SaveAsync(victim);
        await db.FlipCiphertextByteAsync(victim.Id);

        var export = await service.ExportAsync(Passphrase, includeWallpaper: false);

        Assert.Equal(1, export.SkippedCount);
        Assert.Equal(3, export.EntryCount);
    }

    [Fact]
    public async Task Export_rejects_a_short_passphrase()
    {
        var (_, service) = await CreateAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => service.ExportAsync("short", false));
    }

    [Fact]
    public async Task Replace_removes_what_the_backup_does_not_contain_and_keeps_reserved_settings()
    {
        var (source, sourceService) = await CreateAsync();
        await source.Entries.SaveAsync(Entry.Create(new DateOnly(2026, 10, 1), new NotePayload { Text = "from backup" }, _clock));
        var (target, targetService) = await CreateAsync();
        await SeedAsync(target);
        var data = await targetService.OpenAsync((await sourceService.ExportAsync(Passphrase, false)).File, Passphrase);
        var keyChecksBefore = await CountAsync(target, "SELECT COUNT(*) FROM settings WHERE key = 'sys.keyCheck';");

        await targetService.ReplaceAsync(data);

        Assert.Equal(1, await CountAsync(target, "SELECT COUNT(*) FROM entries;"));
        Assert.Equal(0, await CountAsync(target, "SELECT COUNT(*) FROM settings WHERE key = 'app.preferences';"));
        Assert.Equal(1, keyChecksBefore);
        Assert.Equal(1, await CountAsync(target, "SELECT COUNT(*) FROM settings WHERE key = 'sys.keyCheck';"));
    }

    [Fact]
    public async Task Replace_keeps_the_own_picture_when_the_backup_has_none()
    {
        var (source, sourceService) = await CreateAsync();
        await SeedAsync(source);
        var (target, targetService) = await CreateAsync();
        await target.Settings.SetAsync("app.wallpaperImage", "DEVICE");
        var data = await targetService.OpenAsync((await sourceService.ExportAsync(Passphrase, false)).File, Passphrase);

        await targetService.ReplaceAsync(data);

        Assert.Equal("DEVICE", await target.Settings.GetAsync("app.wallpaperImage"));
    }

    [Fact]
    public async Task Replace_overwrites_the_picture_when_the_backup_has_one()
    {
        var (source, sourceService) = await CreateAsync();
        await SeedAsync(source);
        await source.Settings.SetAsync("app.wallpaperImage", "FROMBACKUP");
        var (target, targetService) = await CreateAsync();
        await target.Settings.SetAsync("app.wallpaperImage", "DEVICE");
        var data = await targetService.OpenAsync((await sourceService.ExportAsync(Passphrase, true)).File, Passphrase);

        await targetService.ReplaceAsync(data);

        Assert.Equal("FROMBACKUP", await target.Settings.GetAsync("app.wallpaperImage"));
    }

    [Fact]
    public async Task A_failure_in_the_middle_rolls_everything_back()
    {
        var (source, sourceService) = await CreateAsync();
        await SeedAsync(source);
        var (target, targetService) = await CreateAsync();
        await target.Entries.SaveAsync(Entry.Create(new DateOnly(2026, 10, 1), new NotePayload { Text = "stays" }, _clock));
        await target.Settings.SetAsync("app.modules", "device-modules");
        var data = await targetService.OpenAsync((await sourceService.ExportAsync(Passphrase, false)).File, Passphrase);
        // Fails when the crash entry (not the first one inserted) is written.
        await target.ExecuteAsync("""
            CREATE TRIGGER fail_crash BEFORE INSERT ON entries WHEN NEW.module = 'crash'
            BEGIN SELECT RAISE(ABORT, 'forced'); END;
            """);

        await Assert.ThrowsAnyAsync<Exception>(() => targetService.ReplaceAsync(data));

        Assert.Equal(1, await CountAsync(target, "SELECT COUNT(*) FROM entries;"));
        Assert.Equal("device-modules", await target.Settings.GetAsync("app.modules"));
        var kept = await target.Entries.GetRangeAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 1));
        Assert.Equal("stays", Assert.IsType<NotePayload>(Assert.Single(kept.Entries).Payload).Text);
    }

    [Fact]
    public async Task Replace_ignores_reserved_settings_even_if_a_file_carried_them()
    {
        var (target, service) = await CreateAsync();
        var data = new BackupData(Now, [], new Dictionary<string, string> { ["sys.keyCheck"] = "evil", ["app.modules"] = "[]" }, [], []);

        var result = await service.ReplaceAsync(data);

        Assert.Equal(1, result.SettingsWritten);
        Assert.Equal(1, await CountAsync(target, "SELECT COUNT(*) FROM settings WHERE key = 'sys.keyCheck';"));
    }

    [Fact]
    public async Task Restored_data_is_encrypted_with_the_device_key()
    {
        var (source, sourceService) = await CreateAsync();
        await SeedAsync(source);
        var (target, targetService) = await CreateAsync();
        var data = await targetService.OpenAsync((await sourceService.ExportAsync(Passphrase, false)).File, Passphrase);

        await targetService.ReplaceAsync(data);

        var bytes = await File.ReadAllBytesAsync(target.File.Path);
        foreach (var sentinel in Sentinels.All)
        {
            Assert.False(bytes.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(sentinel)) >= 0);
        }
    }

    [Fact]
    public async Task Wrong_passphrase_changes_nothing()
    {
        var (source, sourceService) = await CreateAsync();
        await SeedAsync(source);
        var (target, targetService) = await CreateAsync();
        var file = (await sourceService.ExportAsync(Passphrase, false)).File;

        await Assert.ThrowsAsync<BackupException>(() => targetService.OpenAsync(file, "another-passphrase-x"));

        Assert.Equal(0, await CountAsync(target, "SELECT COUNT(*) FROM entries;"));
    }

    [Fact]
    public async Task Logs_contain_no_health_data_or_passphrase()
    {
        var (source, sourceService) = await CreateAsync();
        await SeedAsync(source);
        var (_, targetService) = await CreateAsync();
        var data = await targetService.OpenAsync((await sourceService.ExportAsync(Passphrase, false)).File, Passphrase);
        await targetService.ReplaceAsync(data);

        Assert.All(_logs.Logs, log =>
        {
            Assert.Null(log.Exception);
            Assert.All(Sentinels.All.Append(Passphrase), secret =>
            {
                Assert.DoesNotContain(secret, log.Message);
                Assert.DoesNotContain(log.StateValues, v => v?.Contains(secret) == true);
            });
        });
    }
}
