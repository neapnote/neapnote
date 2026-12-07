using Neapnote.Core.Health;
using Neapnote.Core.Platform;
using Neapnote.Core.Tests.Fakes;
using static Neapnote.Core.Tests.Health.HealthSamples;

namespace Neapnote.Core.Tests.Health;

/// <summary>
/// The first import after a restore only adds: Health Connect on a new phone does not know the
/// restored values, and replacing the 30-day window would delete them.
/// </summary>
public class HealthSyncAdditiveTests
{
    private static readonly DateTimeOffset Now = Utc(2026, 11, 6, 12);
    private static readonly IReadOnlySet<HealthDataKind> StepsOnly = new HashSet<HealthDataKind> { HealthDataKind.Steps };

    private readonly FakeHealthDataSource _source = new();
    private readonly InMemoryHealthSampleRepository _samples = new();
    private readonly FakeSettingsRepository _settings = new();
    private readonly HealthSettingsStore _store;
    private readonly HealthSyncService _sync;

    public HealthSyncAdditiveTests()
    {
        _store = new HealthSettingsStore(_settings);
        var clock = new FakeClock(Now);
        _sync = new HealthSyncService(_source, _samples, _store, clock,
            new HealthDayStore(_samples, new InMemoryHealthDayRepository(), _store, clock));
    }

    /// <summary>What a restore leaves: values in the window, no tokens, the given kinds marked.</summary>
    private async Task<List<HealthSample>> RestoredAsync(params HealthDataKind[] marked)
    {
        var restored = Enumerable.Range(1, 10)
            .Select(i => Value(HealthDataKind.Steps, i * 100, Now.AddDays(-i), id: $"backup-{i}"))
            .ToList();
        _samples.Samples.AddRange(restored);
        await _store.SaveSyncStateAsync(HealthSyncState.Empty with { AdditiveKinds = marked.ToHashSet() });
        return restored;
    }

    private async Task<IReadOnlySet<HealthDataKind>> MarkedAsync() => (await _store.LoadSyncStateAsync()).AdditiveKinds;

    [Fact]
    public async Task An_empty_health_connect_keeps_every_restored_value()
    {
        var restored = await RestoredAsync(HealthDataKind.Steps);
        _source.Granted.Add(HealthDataKind.Steps);

        var report = await _sync.SyncAsync(StepsOnly);

        Assert.Equal(HealthSyncOutcome.Completed, report.Outcome);
        Assert.Equal(restored, _samples.Samples);
        Assert.Empty(await MarkedAsync());
        Assert.True((await _store.LoadSyncStateAsync()).Tokens.ContainsKey(HealthDataKind.Steps));
    }

    [Fact]
    public async Task Two_days_in_health_connect_are_added_without_duplicates()
    {
        var restored = await RestoredAsync(HealthDataKind.Steps);
        _source.Granted.Add(HealthDataKind.Steps);
        // The same record under a new ID (written again on the new phone) and one Health Connect alone has.
        var again = restored[0] with { Id = "new-phone-1" };
        var fresh = Value(HealthDataKind.Steps, 42, Now.AddHours(-2), id: "new-phone-2");
        _source.Seed(again);
        _source.Seed(fresh);

        await _sync.SyncAsync(StepsOnly);

        Assert.Equal(11, _samples.Samples.Count);
        Assert.Contains(again, _samples.Samples);
        Assert.Contains(fresh, _samples.Samples);
        Assert.DoesNotContain(restored[0], _samples.Samples);
        Assert.All(restored.Skip(1), r => Assert.Contains(r, _samples.Samples));
    }

    [Fact]
    public async Task Without_a_mark_the_first_import_still_replaces_the_window()
    {
        await RestoredAsync();
        _source.Granted.Add(HealthDataKind.Steps);

        await _sync.SyncAsync(StepsOnly);

        Assert.Empty(_samples.Samples);
    }

    [Fact]
    public async Task The_mark_survives_a_run_without_permission()
    {
        var restored = await RestoredAsync(HealthDataKind.Steps);

        // Nothing granted yet: the restore happened before access was allowed.
        await _sync.SyncAsync(StepsOnly);
        _source.Granted.Add(HealthDataKind.Steps);
        _source.Failures[HealthDataKind.Steps] = HealthSourceFailure.PermissionMissing;
        await _sync.SyncAsync(StepsOnly);
        Assert.Equal([HealthDataKind.Steps], await MarkedAsync());

        _source.Failures.Clear();
        await _sync.SyncAsync(StepsOnly);

        Assert.Equal(restored, _samples.Samples);
        Assert.Empty(await MarkedAsync());
    }

    [Fact]
    public async Task The_mark_survives_an_inactive_kind_and_a_failed_import()
    {
        await RestoredAsync(HealthDataKind.Steps, HealthDataKind.SleepSession);
        _source.Granted.UnionWith([HealthDataKind.Steps, HealthDataKind.SleepSession]);
        _source.Failures[HealthDataKind.Steps] = HealthSourceFailure.RateLimited;

        // Sleep is not wanted (module off), steps fail.
        await _sync.SyncAsync(StepsOnly);

        Assert.Equal([HealthDataKind.SleepSession, HealthDataKind.Steps], (await MarkedAsync()).Order());
        Assert.Equal(10, _samples.Samples.Count);
    }

    [Fact]
    public async Task The_next_run_with_a_token_sees_deletions_again()
    {
        await RestoredAsync(HealthDataKind.Steps);
        _source.Granted.Add(HealthDataKind.Steps);
        var fresh = Value(HealthDataKind.Steps, 42, Now.AddHours(-2), id: "hc-1");
        _source.Seed(fresh);
        await _sync.SyncAsync(StepsOnly);
        Assert.Contains(fresh, _samples.Samples);

        _source.Delete(HealthDataKind.Steps, "hc-1");
        await _sync.SyncAsync(StepsOnly);

        Assert.DoesNotContain(fresh, _samples.Samples);
        Assert.Equal(10, _samples.Samples.Count);
    }

    [Fact]
    public async Task Each_kind_loses_only_its_own_mark()
    {
        await RestoredAsync(HealthDataKind.Steps, HealthDataKind.SleepSession);
        _source.Granted.Add(HealthDataKind.Steps);

        await _sync.SyncAsync(new HashSet<HealthDataKind> { HealthDataKind.Steps, HealthDataKind.SleepSession });

        Assert.Equal([HealthDataKind.SleepSession], await MarkedAsync());
    }
}

public class HealthSyncStateJsonTests
{
    [Fact]
    public void Marks_round_trip_and_an_older_state_has_none()
    {
        var state = HealthSyncState.Empty with { AdditiveKinds = new HashSet<HealthDataKind> { HealthDataKind.Steps } };

        var json = HealthSettingsStore.SerializeSyncState(state);

        Assert.Contains("\"additive\":[\"steps\"]", json);
        Assert.Equal([HealthDataKind.Steps], HealthSettingsStore.ParseSyncState(json)!.AdditiveKinds);
        Assert.Empty(HealthSettingsStore.ParseSyncState("""{"tokens":{"steps":"t1"}}""")!.AdditiveKinds);
        Assert.DoesNotContain("additive", HealthSettingsStore.SerializeSyncState(HealthSyncState.Empty));
    }

    [Fact]
    public void Unknown_kinds_in_the_marks_are_dropped()
    {
        Assert.Equal([HealthDataKind.Steps],
            HealthSettingsStore.ParseSyncState("""{"additive":["steps","bodyTemperature"]}""")!.AdditiveKinds);
    }
}
