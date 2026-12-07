using Microsoft.Extensions.Logging;
using Neapnote.Core.Backup;
using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.Settings;
using Neapnote.Core.Storage;
using Neapnote.Data.Backup;
using Neapnote.Data.Repositories;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Backup;

/// <summary>
/// The process ends in the middle of a replace or merge: the database files as they are just before
/// the commit, opened again, hold the old state, the key check stays readable and the sync state is unchanged.
/// </summary>
public sealed class InterruptedRestoreTests : IDisposable
{
    private const string Device = "com.example.device";
    private const string FromFile = "com.example.file";
    private const int FileSamples = 20_000;
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 2);

    private readonly CapturingLoggerFactory _logs = new();
    private readonly FakeClock _clock = new(Now);
    private readonly OpenDatabase _db;
    private readonly string _copyDirectory;
    private readonly HealthSyncState _deviceState = new(
        new Dictionary<HealthDataKind, string> { [HealthDataKind.Steps] = "device-token" }, Now);

    public InterruptedRestoreTests()
    {
        _db = OpenDatabase.CreateAsync(_logs).GetAwaiter().GetResult();
        _copyDirectory = Path.Combine(_db.File.DirectoryPath, "killed");
    }

    public void Dispose() => _db.Dispose();

    /// <summary>A service whose transaction is copied aside, like a killed process leaves it, just before the commit.</summary>
    private BackupService Service() =>
        new(_db.Database, _db.Entries, _db.Settings, _db.HealthSamples, _db.HealthDays,
            new BackupFile(_logs.CreateLogger<BackupFile>()),
            new RestoreSafetyCopy(_db.Database, new NeapnoteDatabaseOptions(_db.File.Path), _clock,
                _logs.CreateLogger<RestoreSafetyCopy>()),
            _clock, _logs.CreateLogger<BackupService>(), _db.Changes, _db.HealthChanges)
        {
            BeforeCommit = () =>
            {
                Directory.CreateDirectory(_copyDirectory);
                foreach (var suffix in new[] { "", "-wal", "-shm" })
                {
                    var source = _db.File.Path + suffix;
                    if (File.Exists(source))
                    {
                        File.Copy(source, Path.Combine(_copyDirectory, "neapnote.db" + suffix));
                    }
                }

                return Task.CompletedTask;
            },
        };

    private static HealthSample Steps(DateOnly day, string origin, int minute)
    {
        var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddMinutes(minute);
        return new HealthSample(Guid.NewGuid().ToString("D"), HealthDataKind.Steps, origin, day, start,
            start.AddMinutes(1), new HealthPayload { Value = minute % 200 });
    }

    private async Task SeedDeviceAsync()
    {
        await _db.Entries.SaveAsync(Entry.Create(Today, new NotePayload { Text = "device" }, _clock));
        await _db.Settings.SetAsync("app.preferences", "device-preferences");
        await _db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [Steps(Today, Device, 0), Steps(Today, Device, 1)], [], null);
        var store = new HealthSettingsStore(_db.Settings);
        await store.SaveAsync(HealthSettings.Defaults with { Enabled = true });
        await store.SaveSyncStateAsync(_deviceState);
    }

    /// <summary>Many raw values, so that the open transaction spills pages into the -wal before the commit.</summary>
    private static BackupData FileData()
    {
        var entries = Enumerable.Range(1, 50)
            .Select(i => Entry.Create(Today.AddDays(-i), new NotePayload { Text = "file" }, new FakeClock(Now)))
            .ToList();
        var samples = Enumerable.Range(0, FileSamples)
            .Select(i => Steps(Today.AddDays(-1 - i / 1440), FromFile, i % 1440))
            .ToList();
        var settings = new Dictionary<string, string>
        {
            ["app.preferences"] = "file-preferences",
            [HealthSettingsStore.SettingsKey] = HealthSettingsStore.SerializeSettings(HealthSettings.Defaults with { Enabled = true }),
        };
        return new BackupData(Now, entries, settings, samples, []);
    }

    [Fact]
    public async Task A_replace_killed_before_the_commit_leaves_the_old_state()
    {
        await SeedDeviceAsync();

        await Service().ReplaceAsync(FileData());

        // The live database has the file now; the copy shows the moment before the commit.
        Assert.Equal(FileSamples, (await _db.HealthSamples.GetAllAsync()).Samples.Count);
        await AssertCopyHoldsTheDeviceStateAsync();
    }

    [Fact]
    public async Task A_merge_killed_before_the_commit_leaves_the_old_state()
    {
        await SeedDeviceAsync();
        var service = Service();
        var data = FileData();
        var plan = BackupMerger.Plan(data, await service.ReadDeviceEntriesAsync(data.HealthSamples), AppSettings.CreateDefaults());

        await service.MergeAsync(plan);

        Assert.Equal(FileSamples + 2, (await _db.HealthSamples.GetAllAsync()).Samples.Count);
        await AssertCopyHoldsTheDeviceStateAsync();
    }

    private async Task AssertCopyHoldsTheDeviceStateAsync()
    {
        // The uncommitted rows really reached the -wal: otherwise the test would only show the page cache.
        Assert.True(new FileInfo(Path.Combine(_copyDirectory, "neapnote.db-wal")).Length > 1024 * 1024);

        // Opening checks the key check; it throws a KeyMismatchException if that were unreadable.
        using var copy = new NeapnoteDatabase(
            new NeapnoteDatabaseOptions(Path.Combine(_copyDirectory, "neapnote.db")), _db.Keys, _logs);
        await copy.OpenAsync();
        var entries = new EntryRepository(copy, _logs.CreateLogger<EntryRepository>(), new EntryChanges());
        var settings = new SettingsRepository(copy, _logs.CreateLogger<SettingsRepository>());
        var samples = new HealthSampleRepository(copy, _logs.CreateLogger<HealthSampleRepository>(), new HealthValueChanges());

        var all = await entries.GetRangeAsync(DateOnly.MinValue, DateOnly.MaxValue);
        Assert.Equal(0, all.SkippedCount);
        Assert.Equal("device", Assert.IsType<NotePayload>(Assert.Single(all.Entries).Payload).Text);
        Assert.Equal("device-preferences", await settings.GetAsync("app.preferences"));
        var stored = await samples.GetAllAsync();
        Assert.Equal(0, stored.SkippedCount);
        Assert.All(stored.Samples, s => Assert.Equal(Device, s.Origin));
        Assert.Equal(2, stored.Samples.Count);
        var state = await new HealthSettingsStore(settings).LoadSyncStateAsync();
        Assert.Equal(_deviceState.Tokens, state.Tokens);
        Assert.Empty(state.AdditiveKinds);
        Assert.Equal(_deviceState.LastCompleteRunUtc, state.LastCompleteRunUtc);
    }
}
