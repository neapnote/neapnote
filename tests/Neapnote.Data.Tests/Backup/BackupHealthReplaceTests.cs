using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Backup;
using Neapnote.Core.Health;
using Neapnote.Data.Backup;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Backup;

/// <summary>"Replace" with health values: the file wins, unless it says nothing about them.</summary>
public sealed class BackupHealthReplaceTests : IDisposable
{
    private const string Device = "com.example.device";
    private const string FromFile = "com.example.file";
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 2);

    private readonly CapturingLoggerFactory _logs = new();
    private readonly FakeClock _clock = new(Now);
    private readonly OpenDatabase _db;
    private readonly BackupService _service;
    private readonly HealthSettingsStore _store;

    public BackupHealthReplaceTests()
    {
        _db = OpenDatabase.CreateAsync(_logs).GetAwaiter().GetResult();
        var copy = new RestoreSafetyCopy(_db.Database, new NeapnoteDatabaseOptions(_db.File.Path), _clock,
            _logs.CreateLogger<RestoreSafetyCopy>());
        _service = new BackupService(_db.Database, _db.Entries, _db.Settings, _db.HealthSamples, _db.HealthDays,
            new BackupFile(_logs.CreateLogger<BackupFile>()), copy, _clock, _logs.CreateLogger<BackupService>(),
            _db.Changes, _db.HealthChanges);
        _store = new HealthSettingsStore(_db.Settings);
    }

    public void Dispose() => _db.Dispose();

    private static HealthSample Steps(DateOnly day, string origin, int hour = 9, string? id = null)
    {
        var start = new DateTimeOffset(day.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.Zero);
        return new HealthSample(id ?? Guid.NewGuid().ToString("D"), HealthDataKind.Steps, origin, day, start,
            start.AddMinutes(15), new HealthPayload { Value = 100 + hour });
    }

    private static HealthDay Day(DateOnly day, string origin, double steps = 1000) =>
        new(day) { Steps = new HealthValue(steps, origin) };

    /// <summary>A device that synced: values, day values, tokens, a day basis and the prompt counter.</summary>
    private async Task SeedDeviceAsync()
    {
        await _db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [Steps(Today, Device), Steps(Today.AddDays(-1), Device)], [], null);
        await _db.HealthDays.WriteDaysAsync([Day(Today, Device), Day(Today.AddDays(-1), Device)]);
        await _store.SaveAsync(HealthSettings.Defaults with { Enabled = true });
        await _store.SaveSyncStateAsync(new HealthSyncState(
            new Dictionary<HealthDataKind, string> { [HealthDataKind.Steps] = "device-token" }, Now));
        await _store.SaveDayBasisAsync(new HealthDayBasis(1, new Dictionary<HealthDataKind, string>()));
        await _store.SaveAccessPromptAsync(new HealthAccessPromptState(2, Today));
    }

    private static BackupData File(IReadOnlyList<HealthSample>? samples = null, IReadOnlyList<HealthDay>? days = null,
        HealthSettings? health = null)
    {
        var settings = new Dictionary<string, string> { ["app.preferences"] = "{}" };
        if (health is not null)
        {
            settings[HealthSettingsStore.SettingsKey] = HealthSettingsStore.SerializeSettings(health);
        }

        return new BackupData(Now, [], settings, samples ?? [], days ?? []);
    }

    private async Task<List<HealthSample>> SamplesAsync() => [.. (await _db.HealthSamples.GetAllAsync()).Samples];

    private async Task<List<HealthDay>> DaysAsync() =>
        [.. (await _db.HealthDays.GetRangeAsync(DateOnly.MinValue, DateOnly.MaxValue)).Days];

    [Fact]
    public async Task Replacing_reports_a_change_of_the_health_values_and_the_entries()
    {
        await SeedDeviceAsync();
        var (health, entries) = (_db.HealthChanges.Version, _db.Changes.Version);

        await _service.ReplaceAsync(File([Steps(Today, FromFile)], [Day(Today, FromFile)],
            HealthSettings.Defaults with { Enabled = true, HeartEnabled = false }));

        // The analysis keeps its result until one of them moves on; the settings ("Pulse values") come with them.
        Assert.NotEqual(health, _db.HealthChanges.Version);
        Assert.NotEqual(entries, _db.Changes.Version);
    }

    [Fact]
    public async Task Replacing_logs_where_the_time_went_and_nothing_else()
    {
        await SeedDeviceAsync();
        var samples = Enumerable.Range(0, 50).Select(i => Steps(Today.AddDays(-1 - i % 20), FromFile, hour: i % 24)).ToList();

        await _service.ReplaceAsync(File(samples, [Day(Today, FromFile)], HealthSettings.Defaults with { Enabled = true }));

        var phases = Assert.Single(_logs.Logs, l => l.EventId.Id == 5020);
        // Nine durations, all numbers: no day, origin or value can slip in.
        var values = phases.StateValues.Where(v => v is null || !v.Contains('{')).ToList();
        Assert.Equal(9, values.Count);
        Assert.All(values, v => Assert.True(long.TryParse(v, out var ms) && ms >= 0, v));
    }

    [Fact]
    public async Task The_health_values_of_the_file_replace_those_of_the_device()
    {
        await SeedDeviceAsync();
        var samples = new[] { Steps(Today.AddDays(-5), FromFile, id: "file-1") };
        var days = new[] { Day(Today.AddYears(-2), FromFile), Day(Today.AddDays(-5), FromFile) };

        var result = await _service.ReplaceAsync(File(samples, days, HealthSettings.Defaults with { Enabled = true, HeartEnabled = false }));

        Assert.Equal(samples, await SamplesAsync());
        Assert.Equal(days, await DaysAsync());
        Assert.Equal(2, result.HealthDays);
        var health = await _store.LoadAsync();
        Assert.True(health.Enabled);
        Assert.False(health.HeartEnabled);
    }

    [Fact]
    public async Task After_replacing_there_are_no_tokens_and_every_kind_imports_additively()
    {
        await SeedDeviceAsync();

        await _service.ReplaceAsync(File([Steps(Today, FromFile)], [], HealthSettings.Defaults));

        var state = await _store.LoadSyncStateAsync();
        Assert.Empty(state.Tokens);
        Assert.Null(state.LastCompleteRunUtc);
        Assert.Equal(HealthKinds.All.Order(), state.AdditiveKinds.Order());
        Assert.Null(await _store.LoadDayBasisAsync());
        Assert.Equal(HealthAccessPromptState.Empty, await _store.LoadAccessPromptAsync());
    }

    [Fact]
    public async Task Day_values_alone_also_mark_every_kind()
    {
        await _service.ReplaceAsync(File(days: [Day(Today.AddYears(-1), FromFile)]));

        Assert.Equal(HealthKinds.All.Count, (await _store.LoadSyncStateAsync()).AdditiveKinds.Count);
    }

    [Fact]
    public async Task A_file_that_says_nothing_about_health_leaves_everything_on_the_device()
    {
        await SeedDeviceAsync();
        var samplesBefore = await SamplesAsync();
        var daysBefore = await DaysAsync();

        var result = await _service.ReplaceAsync(File());

        Assert.Equal(samplesBefore, await SamplesAsync());
        Assert.Equal(daysBefore, await DaysAsync());
        Assert.Equal(0, result.HealthDays);
        Assert.True((await _store.LoadAsync()).Enabled);
        Assert.Equal("device-token", (await _store.LoadSyncStateAsync()).Tokens[HealthDataKind.Steps]);
        Assert.NotNull(await _store.LoadDayBasisAsync());
        Assert.Equal(2, (await _store.LoadAccessPromptAsync()).Count);
    }

    [Fact]
    public async Task Health_settings_without_values_remove_the_device_values_and_mark_nothing()
    {
        await SeedDeviceAsync();

        await _service.ReplaceAsync(File(health: HealthSettings.Defaults with { Enabled = true }));

        Assert.Empty(await SamplesAsync());
        Assert.Empty(await DaysAsync());
        // Nothing to protect: the next import may replace its window as usual.
        Assert.Equal(HealthSyncState.Empty.Tokens, (await _store.LoadSyncStateAsync()).Tokens);
        Assert.Empty((await _store.LoadSyncStateAsync()).AdditiveKinds);
    }

    [Fact]
    public async Task A_failure_while_inserting_health_values_rolls_everything_back()
    {
        await SeedDeviceAsync();
        await _db.ExecuteAsync("""
            CREATE TRIGGER fail_sample BEFORE INSERT ON health_samples WHEN NEW.id = 'file-2'
            BEGIN SELECT RAISE(ABORT, 'forced'); END;
            """);
        var samplesBefore = await SamplesAsync();
        var daysBefore = await DaysAsync();

        await Assert.ThrowsAsync<SqliteException>(() => _service.ReplaceAsync(File(
            [Steps(Today, FromFile, 8, "file-1"), Steps(Today, FromFile, 9, "file-2")], [Day(Today, FromFile)],
            HealthSettings.Defaults)));

        Assert.Equal(samplesBefore, await SamplesAsync());
        Assert.Equal(daysBefore, await DaysAsync());
        Assert.Equal("device-token", (await _store.LoadSyncStateAsync()).Tokens[HealthDataKind.Steps]);
        Assert.True((await _store.LoadAsync()).Enabled);
    }

    [Fact]
    public async Task A_backup_round_trip_restores_every_health_value_on_a_fresh_device()
    {
        await SeedDeviceAsync();
        await _db.HealthDays.WriteDaysAsync([Day(Today.AddYears(-2), Device, 4321)]);
        var export = await _service.ExportAsync("correct-horse-battery-staple", includeWallpaper: false);
        using var fresh = await OpenDatabase.CreateAsync(_logs);
        var target = new BackupService(fresh.Database, fresh.Entries, fresh.Settings, fresh.HealthSamples, fresh.HealthDays,
            new BackupFile(_logs.CreateLogger<BackupFile>()),
            new RestoreSafetyCopy(fresh.Database, new NeapnoteDatabaseOptions(fresh.File.Path), _clock,
                _logs.CreateLogger<RestoreSafetyCopy>()),
            _clock, _logs.CreateLogger<BackupService>());

        await target.ReplaceAsync(await target.OpenAsync(export.File, "correct-horse-battery-staple"));

        Assert.Equal((await SamplesAsync()).OrderBy(s => s.Id), (await fresh.HealthSamples.GetAllAsync()).Samples.OrderBy(s => s.Id));
        Assert.Equal(await DaysAsync(), (await fresh.HealthDays.GetRangeAsync(DateOnly.MinValue, DateOnly.MaxValue)).Days);
        Assert.True((await new HealthSettingsStore(fresh.Settings).LoadAsync()).Enabled);
    }
}
