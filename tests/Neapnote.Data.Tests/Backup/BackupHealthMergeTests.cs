using Microsoft.Extensions.Logging;
using Neapnote.Core.Backup;
using Neapnote.Core.Health;
using Neapnote.Core.Settings;
using Neapnote.Data.Backup;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Backup;

/// <summary>"Merge" with health values: the device wins, tokens stay, no duplicates.</summary>
public sealed class BackupHealthMergeTests : IDisposable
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

    public BackupHealthMergeTests()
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

    private static BackupData File(IReadOnlyList<HealthSample>? samples = null, IReadOnlyList<HealthDay>? days = null) =>
        new(Now, [], new Dictionary<string, string>(), samples ?? [], days ?? []);

    private async Task<MergeResult> MergeAsync(BackupData file)
    {
        var plan = BackupMerger.Plan(file, await _service.ReadDeviceEntriesAsync(file.HealthSamples), AppSettings.CreateDefaults());
        return await _service.MergeAsync(plan);
    }

    private async Task<List<HealthSample>> SamplesAsync() => [.. (await _db.HealthSamples.GetAllAsync()).Samples];

    [Fact]
    public async Task Merging_reports_a_change_of_the_health_values_and_the_entries()
    {
        var (health, entries) = (_db.HealthChanges.Version, _db.Changes.Version);

        await MergeAsync(File([Steps(Today.AddDays(-40), FromFile)], [new HealthDay(Today) { Steps = new HealthValue(1, FromFile) }]));

        Assert.NotEqual(health, _db.HealthChanges.Version);
        Assert.NotEqual(entries, _db.Changes.Version);
    }

    [Fact]
    public async Task Missing_values_are_added_without_duplicates_and_the_device_day_wins()
    {
        var known = Steps(Today, Device, 9, "same-id");
        var copy = Steps(Today, Device, 10, "device-id");
        await _db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [known, copy], [], null);
        await _db.HealthDays.WriteDaysAsync([new HealthDay(Today) { Steps = new HealthValue(209, Device) }]);
        var fresh = Steps(Today.AddDays(-40), FromFile, 9, "file-only");

        var result = await MergeAsync(File(
            [known with { Payload = new HealthPayload { Value = 1 } }, copy with { Id = "file-id" }, fresh],
            [
                new HealthDay(Today) { Steps = new HealthValue(1, FromFile), RestingHeartRate = new HealthValue(55, FromFile) },
                new HealthDay(Today.AddYears(-2)) { Steps = new HealthValue(3000, FromFile) },
            ]));

        Assert.Equal(1, result.HealthSamplesAdded);
        Assert.Equal(2, result.HealthDaysWritten);
        Assert.Equal(new[] { known, copy, fresh }.OrderBy(s => s.Id), (await SamplesAsync()).OrderBy(s => s.Id));
        var days = (await _db.HealthDays.GetRangeAsync(DateOnly.MinValue, DateOnly.MaxValue)).Days;
        Assert.Equal(new HealthValue(209, Device), days.Single(d => d.Day == Today).Steps);
        Assert.Equal(new HealthValue(55, FromFile), days.Single(d => d.Day == Today).RestingHeartRate);
        Assert.Equal(3000, days.Single(d => d.Day == Today.AddYears(-2)).Steps?.Value);
    }

    [Fact]
    public async Task Values_with_the_same_start_are_matched_one_by_one()
    {
        // Device: one item of a meal read from Health Connect, and an unreadable row at another meal.
        var stored = Steps(Today, Device, 12, "device-1");
        var broken = Steps(Today, Device, 18, "device-2");
        await _db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [stored, broken], [], null);
        await _db.ExecuteAsync("UPDATE health_samples SET tag = zeroblob(16) WHERE id = 'device-2';");

        var twin = stored with { Id = "file-2" };
        var otherItem = stored with { Id = "file-3", Payload = new HealthPayload { Value = 7 } };
        var nextToBroken = broken with { Id = "file-5", Payload = new HealthPayload { Value = 8 } };
        var result = await MergeAsync(File(
            [stored with { Id = "file-1" }, twin, otherItem, broken with { Id = "file-4" }, nextToBroken]));

        Assert.Equal(3, result.HealthSamplesAdded);
        Assert.Equal(["device-1", "file-2", "file-3", "file-5"],
            (await SamplesAsync()).Select(s => s.Id).Order());
    }

    [Fact]
    public async Task A_value_stored_by_its_id_is_no_copy_for_its_twin()
    {
        var stored = Steps(Today, Device, 12, "x");
        await _db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [stored], [], null);

        var twin = stored with { Id = "y" };
        var result = await MergeAsync(File([stored, twin]));

        Assert.Equal(1, result.HealthSamplesAdded);
        Assert.Equal(["x", "y"], (await SamplesAsync()).Select(s => s.Id).Order());
    }

    [Fact]
    public async Task Tokens_stay_and_only_kinds_without_a_token_are_marked()
    {
        await _store.SaveSyncStateAsync(new HealthSyncState(
            new Dictionary<HealthDataKind, string> { [HealthDataKind.Steps] = "device-token" }, Now));
        await _store.SaveDayBasisAsync(new HealthDayBasis(1, new Dictionary<HealthDataKind, string>()));

        await MergeAsync(File([Steps(Today.AddDays(-3), FromFile)]));

        var state = await _store.LoadSyncStateAsync();
        Assert.Equal("device-token", state.Tokens[HealthDataKind.Steps]);
        Assert.Equal(Now, state.LastCompleteRunUtc);
        Assert.DoesNotContain(HealthDataKind.Steps, state.AdditiveKinds);
        Assert.Equal(HealthKinds.All.Count - 1, state.AdditiveKinds.Count);
        Assert.Null(await _store.LoadDayBasisAsync());
    }

    [Fact]
    public async Task On_a_device_without_tokens_every_kind_is_marked()
    {
        await MergeAsync(File(days: [new HealthDay(Today.AddYears(-1)) { Steps = new HealthValue(1, FromFile) }]));

        Assert.Equal(HealthKinds.All.Order(), (await _store.LoadSyncStateAsync()).AdditiveKinds.Order());
    }

    [Fact]
    public async Task Nothing_to_add_leaves_the_sync_state_alone()
    {
        await _store.SaveDayBasisAsync(new HealthDayBasis(1, new Dictionary<HealthDataKind, string>()));

        await MergeAsync(File());

        Assert.Empty((await _store.LoadSyncStateAsync()).AdditiveKinds);
        Assert.NotNull(await _store.LoadDayBasisAsync());
    }

    [Fact]
    public async Task A_value_stored_in_the_meantime_rolls_the_merge_back()
    {
        var fresh = Steps(Today.AddDays(-3), FromFile, 9, "file-1");
        var plan = BackupMerger.Plan(File([fresh], [new HealthDay(Today.AddYears(-1)) { Steps = new HealthValue(1, FromFile) }]),
            await _service.ReadDeviceEntriesAsync([fresh]), AppSettings.CreateDefaults());
        var synced = fresh with { Payload = new HealthPayload { Value = 10 } };
        await _db.HealthSamples.ApplyAsync(HealthDataKind.Steps, [synced], [], null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.MergeAsync(plan));

        Assert.Equal([synced], await SamplesAsync());
        Assert.Empty((await _db.HealthDays.GetRangeAsync(DateOnly.MinValue, DateOnly.MaxValue)).Days);
        Assert.Empty((await _store.LoadSyncStateAsync()).AdditiveKinds);
    }
}
