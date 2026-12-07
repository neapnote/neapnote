using Neapnote.Core.Health;
using Neapnote.Core.Platform;
using Neapnote.Core.Tests.Fakes;
using static Neapnote.Core.Tests.Health.HealthSamples;

namespace Neapnote.Core.Tests.Health;

public class HealthSyncServiceTests
{
    private static readonly DateTimeOffset Now = Utc(2026, 11, 6, 12);

    private readonly FakeHealthDataSource _source = new();
    private readonly InMemoryHealthSampleRepository _samples = new();
    private readonly FakeSettingsRepository _settings = new();
    private readonly FakeClock _clock = new(Now);
    private readonly HealthSyncService _sync;
    private readonly HealthSettingsStore _store;
    private readonly InMemoryHealthDayRepository _days = new();
    private readonly HealthDayStore _dayStore;

    public HealthSyncServiceTests()
    {
        _store = new HealthSettingsStore(_settings);
        _dayStore = new HealthDayStore(_samples, _days, _store, _clock);
        _sync = new HealthSyncService(_source, _samples, _store, _clock, _dayStore);
    }

    private static readonly IReadOnlySet<HealthDataKind> StepsOnly = new HashSet<HealthDataKind> { HealthDataKind.Steps };

    [Fact]
    public async Task Without_health_connect_nothing_happens()
    {
        _source.Availability = HealthAvailability.NotSupported;

        var report = await _sync.SyncAsync(StepsOnly);

        Assert.Equal(HealthSyncOutcome.NotSupported, report.Outcome);
        Assert.Empty(_source.Reads);
        Assert.Equal(0, _settings.Writes);
    }

    [Fact]
    public async Task Nothing_granted_reads_nothing()
    {
        var report = await _sync.SyncAsync(StepsOnly);

        Assert.Equal(HealthSyncOutcome.NothingGranted, report.Outcome);
        Assert.Empty(_source.Reads);
    }

    [Fact]
    public async Task Only_kinds_that_are_wanted_and_granted_are_read()
    {
        _source.Granted.UnionWith([HealthDataKind.Steps, HealthDataKind.HeartRate]);

        var report = await _sync.SyncAsync(new HashSet<HealthDataKind> { HealthDataKind.Steps, HealthDataKind.SleepSession });

        Assert.Equal([HealthDataKind.Steps], report.Kinds.Select(k => k.Kind));
        Assert.Equal([HealthDataKind.Steps], _source.Reads.Select(r => r.Kind));
    }

    [Fact]
    public async Task The_first_sync_imports_the_last_30_days_and_keeps_a_token()
    {
        _source.Granted.Add(HealthDataKind.Steps);
        _source.Seed(Value(HealthDataKind.Steps, 100, Now.AddDays(-2)));
        _source.Seed(Value(HealthDataKind.Steps, 50, Now.AddDays(-45)));

        var report = await _sync.SyncAsync(StepsOnly);

        Assert.Equal(HealthSyncOutcome.Completed, report.Outcome);
        var kind = Assert.Single(report.Kinds);
        Assert.Equal(HealthSyncMode.Full, kind.Mode);
        Assert.Equal(1, kind.Written);
        Assert.Equal((HealthDataKind.Steps, Now.AddDays(-30), Now), Assert.Single(_source.Reads));
        var state = await _store.LoadSyncStateAsync();
        Assert.True(state.Tokens.ContainsKey(HealthDataKind.Steps));
        Assert.Equal(Now, state.LastCompleteRunUtc);
    }

    [Fact]
    public async Task All_pages_are_read()
    {
        _source.Granted.Add(HealthDataKind.Steps);
        _source.PageSize = 2;
        for (var i = 0; i < 5; i++)
        {
            _source.Seed(Value(HealthDataKind.Steps, i + 1, Now.AddHours(-i - 1)));
        }

        await _sync.SyncAsync(StepsOnly);

        Assert.Equal(5, _samples.Samples.Count);
        Assert.Equal(3, _source.Reads.Count);
    }

    [Fact]
    public async Task Later_syncs_apply_only_changes()
    {
        _source.Granted.Add(HealthDataKind.Steps);
        var kept = Value(HealthDataKind.Steps, 100, Now.AddDays(-2));
        var removed = Value(HealthDataKind.Steps, 200, Now.AddDays(-1));
        _source.Seed(kept);
        _source.Seed(removed);
        await _sync.SyncAsync(StepsOnly);

        var added = Value(HealthDataKind.Steps, 300, Now.AddHours(-1));
        _source.Add(added);
        _source.Delete(HealthDataKind.Steps, removed.Id);
        _clock.Advance(TimeSpan.FromHours(1));
        var report = await _sync.SyncAsync(StepsOnly);

        var kind = Assert.Single(report.Kinds);
        Assert.Equal(HealthSyncMode.Incremental, kind.Mode);
        Assert.Equal((1, 1), (kind.Written, kind.Deleted));
        Assert.Single(_source.Reads);
        Assert.Equal([kept, added], _samples.Samples.OrderBy(s => s.StartUtc));
    }

    [Fact]
    public async Task Change_pages_are_followed_and_the_token_saved_after_each()
    {
        _source.Granted.Add(HealthDataKind.Steps);
        await _sync.SyncAsync(StepsOnly);
        _source.PageSize = 2;
        for (var i = 0; i < 5; i++)
        {
            _source.Add(Value(HealthDataKind.Steps, i + 1, Now.AddMinutes(-15 * (i + 1))));
        }

        // The day values were computed once (app start), so the run only refreshes days and saves tokens.
        await _dayStore.EnsureCurrentAsync();
        var writesBefore = _settings.Writes;
        await _sync.SyncAsync(StepsOnly);

        Assert.Equal(5, _samples.Samples.Count);
        Assert.Equal(3, _source.ChangeCalls.Count);
        // Three token saves, the completed run, and the day basis: the steps got their first source.
        Assert.Equal(writesBefore + 5, _settings.Writes);

        // A further run sees nothing new.
        var again = await _sync.SyncAsync(StepsOnly);
        Assert.Equal(0, again.Written);
    }

    [Fact]
    public async Task An_expired_token_triggers_a_full_import_that_drops_deleted_records()
    {
        _source.Granted.Add(HealthDataKind.Steps);
        var gone = Value(HealthDataKind.Steps, 200, Now.AddDays(-3));
        var old = Value(HealthDataKind.Steps, 50, Now.AddDays(-40));
        _samples.Samples.Add(old);
        _source.Seed(gone);
        await _sync.SyncAsync(StepsOnly);
        var token = (await _store.LoadSyncStateAsync()).Tokens[HealthDataKind.Steps];

        // While no token was valid, the record disappeared and a new one came.
        _source.Records[HealthDataKind.Steps].Clear();
        var fresh = Value(HealthDataKind.Steps, 300, Now.AddHours(-2));
        _source.Seed(fresh);
        _source.ExpiredTokens.Add(token);
        var report = await _sync.SyncAsync(StepsOnly);

        Assert.Equal(HealthSyncMode.FullAfterExpiredToken, Assert.Single(report.Kinds).Mode);
        Assert.Equal(HealthSyncOutcome.Completed, report.Outcome);
        // Older than the window stays: it exists only here (and in backups).
        Assert.Equal([old, fresh], _samples.Samples.OrderBy(s => s.StartUtc));
        Assert.NotEqual(token, (await _store.LoadSyncStateAsync()).Tokens[HealthDataKind.Steps]);
    }

    [Fact]
    public async Task A_kind_that_is_no_longer_granted_loses_its_token_but_keeps_its_data()
    {
        _source.Granted.Add(HealthDataKind.Steps);
        _source.Seed(Value(HealthDataKind.Steps, 100, Now.AddDays(-1)));
        await _sync.SyncAsync(StepsOnly);

        _source.Granted.Clear();
        await _sync.SyncAsync(StepsOnly);

        Assert.Empty((await _store.LoadSyncStateAsync()).Tokens);
        Assert.Single(_samples.Samples);

        // Granted again: a full import.
        _source.Granted.Add(HealthDataKind.Steps);
        Assert.Equal(HealthSyncMode.Full, Assert.Single((await _sync.SyncAsync(StepsOnly)).Kinds).Mode);
    }

    [Fact]
    public async Task A_kind_no_longer_wanted_loses_its_token()
    {
        _source.Granted.UnionWith([HealthDataKind.Steps, HealthDataKind.SleepSession]);
        await _sync.SyncAsync(new HashSet<HealthDataKind> { HealthDataKind.Steps, HealthDataKind.SleepSession });

        await _sync.SyncAsync(StepsOnly);

        Assert.Equal([HealthDataKind.Steps], (await _store.LoadSyncStateAsync()).Tokens.Keys);
    }

    [Fact]
    public async Task A_missing_permission_drops_the_token_and_the_run_goes_on()
    {
        _source.Granted.UnionWith([HealthDataKind.Steps, HealthDataKind.SleepSession]);
        var both = new HashSet<HealthDataKind> { HealthDataKind.Steps, HealthDataKind.SleepSession };
        await _sync.SyncAsync(both);
        _source.Failures[HealthDataKind.SleepSession] = HealthSourceFailure.PermissionMissing;

        var report = await _sync.SyncAsync(both);

        Assert.Equal(HealthSyncOutcome.Partial, report.Outcome);
        Assert.Equal(HealthSourceFailure.PermissionMissing,
            report.Kinds.Single(k => k.Kind == HealthDataKind.SleepSession).Failure);
        Assert.Null(report.Kinds.Single(k => k.Kind == HealthDataKind.Steps).Failure);
        Assert.Equal([HealthDataKind.Steps], (await _store.LoadSyncStateAsync()).Tokens.Keys);
    }

    [Theory]
    [InlineData(HealthSourceFailure.NotForeground)]
    [InlineData(HealthSourceFailure.RateLimited)]
    [InlineData(HealthSourceFailure.Unavailable)]
    public async Task Leaving_the_foreground_or_a_quota_stops_the_run_and_keeps_tokens(HealthSourceFailure failure)
    {
        // Kinds run in enum order: sleep before steps.
        _source.Granted.UnionWith([HealthDataKind.SleepSession, HealthDataKind.Steps]);
        var both = new HashSet<HealthDataKind> { HealthDataKind.Steps, HealthDataKind.SleepSession };
        await _sync.SyncAsync(both);
        var tokens = (await _store.LoadSyncStateAsync()).Tokens;
        _source.Failures[HealthDataKind.SleepSession] = failure;

        var report = await _sync.SyncAsync(both);

        var only = Assert.Single(report.Kinds);
        Assert.Equal((HealthDataKind.SleepSession, (HealthSourceFailure?)failure, "FakeError"),
            (only.Kind, only.Failure, only.ErrorType));
        Assert.Equal(tokens, (await _store.LoadSyncStateAsync()).Tokens);
        Assert.Equal(Now, (await _store.LoadSyncStateAsync()).LastCompleteRunUtc);
    }

    [Fact]
    public async Task A_failure_while_reading_the_window_keeps_the_previous_data()
    {
        _source.Granted.Add(HealthDataKind.Steps);
        var stored = Value(HealthDataKind.Steps, 100, Now.AddDays(-1));
        _samples.Samples.Add(stored);
        _source.PageSize = 1;
        _source.Seed(Value(HealthDataKind.Steps, 1, Now.AddHours(-1)));
        _source.Seed(Value(HealthDataKind.Steps, 2, Now.AddHours(-2)));
        _source.Failures[HealthDataKind.Steps] = HealthSourceFailure.NotForeground;
        _source.FailAfterCalls = 2; // token and first page succeed, second page fails

        var report = await _sync.SyncAsync(StepsOnly);

        Assert.Equal(HealthSyncOutcome.Partial, report.Outcome);
        Assert.Equal([stored], _samples.Samples);
        Assert.Empty((await _store.LoadSyncStateAsync()).Tokens);
    }

    [Fact]
    public async Task A_failure_asking_for_permissions_is_a_run_failure()
    {
        _source.GrantedFailure = HealthSourceFailure.Unavailable;

        var report = await _sync.SyncAsync(StepsOnly);

        Assert.Equal(HealthSyncOutcome.Partial, report.Outcome);
        Assert.Equal(HealthSourceFailure.Unavailable, report.RunFailure);
        Assert.Empty(report.Kinds);
    }

    [Fact]
    public async Task Invalid_records_are_counted_as_rejected()
    {
        _source.Granted.Add(HealthDataKind.Steps);
        _source.Seed(Value(HealthDataKind.Steps, -10, Now.AddHours(-1)));

        var report = await _sync.SyncAsync(StepsOnly);

        Assert.Equal(1, Assert.Single(report.Kinds).Rejected);
        Assert.Empty(_samples.Samples);
    }

    [Fact]
    public async Task Calls_during_a_run_share_one_follow_up_run()
    {
        _source.Granted.Add(HealthDataKind.Steps);
        _source.GrantedGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = _sync.SyncAsync(StepsOnly);
        var second = _sync.SyncAsync(StepsOnly);
        var third = _sync.SyncAsync(StepsOnly);
        _source.GrantedGate.SetResult();
        await Task.WhenAll(first, second);

        Assert.NotSame(first, second);
        Assert.Same(second, third);
        Assert.Equal(HealthSyncOutcome.Completed, (await second).Outcome);
        Assert.Single(_source.Reads);
        Assert.Single(_source.ChangeCalls);
    }

    [Fact]
    public async Task A_kind_allowed_while_a_run_reads_is_read_by_the_follow_up()
    {
        var stepsAndSleep = new HashSet<HealthDataKind> { HealthDataKind.Steps, HealthDataKind.SleepSession };
        _source.Granted.Add(HealthDataKind.Steps);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _source.ReadGate = gate;

        var first = _sync.SyncAsync(stepsAndSleep);
        await _source.ReadStarted.Task;
        _source.Granted.Add(HealthDataKind.SleepSession);
        var second = _sync.SyncAsync(stepsAndSleep);
        gate.SetResult();

        Assert.Equal([HealthDataKind.Steps], (await first).Kinds.Select(k => k.Kind));
        Assert.Contains(HealthDataKind.SleepSession, (await second).Kinds.Select(k => k.Kind));
    }

    [Fact]
    public async Task The_follow_up_gets_the_kinds_of_every_call_that_joined_it()
    {
        _source.Granted.UnionWith([HealthDataKind.Steps, HealthDataKind.SleepSession]);
        _source.GrantedGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = _sync.SyncAsync(StepsOnly);
        var second = _sync.SyncAsync(StepsOnly);
        var third = _sync.SyncAsync(new HashSet<HealthDataKind> { HealthDataKind.SleepSession });
        _source.GrantedGate.SetResult();
        await first;

        Assert.Equal([HealthDataKind.SleepSession, HealthDataKind.Steps], (await third).Kinds.Select(k => k.Kind).Order());
        Assert.Same(second, third);
    }

    [Fact]
    public async Task The_follow_up_runs_also_after_a_failed_run()
    {
        _source.Granted.Add(HealthDataKind.Steps);
        _source.GrantedGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _samples.FailApplyWith = new InvalidOperationException();

        var first = _sync.SyncAsync(StepsOnly);
        var second = _sync.SyncAsync(StepsOnly);
        _source.GrantedGate.SetResult();

        await Assert.ThrowsAsync<InvalidOperationException>(() => first);
        await Assert.ThrowsAsync<InvalidOperationException>(() => second);
        Assert.Equal(2, _source.Reads.Count);
    }

    [Fact]
    public async Task A_cancelled_follow_up_does_not_start()
    {
        _source.Granted.Add(HealthDataKind.Steps);
        _source.ReadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop = new CancellationTokenSource();

        var first = _sync.SyncAsync(StepsOnly, stop.Token);
        await _source.ReadStarted.Task;
        var second = _sync.SyncAsync(StepsOnly, stop.Token);
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
        Assert.Empty(_source.Reads);
    }

    [Fact]
    public async Task An_unreadable_sync_state_counts_as_empty()
    {
        var store = new HealthSettingsStore(new UnreadableSettings());

        Assert.Equal(HealthSyncState.Empty, await store.LoadSyncStateAsync());
        await Assert.ThrowsAsync<Neapnote.Core.Storage.RecordUnreadableException>(() => store.LoadAsync());
    }

    private sealed class UnreadableSettings : Neapnote.Core.Storage.ISettingsRepository
    {
        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            throw Neapnote.Core.Storage.RecordUnreadableException.ForSetting("CryptographicException");

        public Task SetAsync(string key, string value, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    [Fact]
    public async Task The_day_values_of_the_changed_days_are_computed()
    {
        _source.Granted.Add(HealthDataKind.Steps);
        await _dayStore.EnsureCurrentAsync();
        _source.Seed(Value(HealthDataKind.Steps, 100, Now.AddDays(-2)));
        await _sync.SyncAsync(StepsOnly);

        var removed = Value(HealthDataKind.Steps, 200, Now.AddHours(-2));
        _source.Add(removed);
        await _sync.SyncAsync(StepsOnly);
        Assert.Equal(200, _days.Days[DateOnly.FromDateTime(Now.UtcDateTime)].Steps?.Value);

        _source.Delete(HealthDataKind.Steps, removed.Id);
        await _sync.SyncAsync(StepsOnly);

        Assert.Equal([DateOnly.FromDateTime(Now.AddDays(-2).UtcDateTime)], _days.Days.Keys);
    }

    [Fact]
    public async Task One_run_computes_the_changed_days_once_for_all_kinds()
    {
        var kinds = new HashSet<HealthDataKind> { HealthDataKind.Steps, HealthDataKind.Distance };
        _source.Granted.UnionWith(kinds);
        _source.Seed(Value(HealthDataKind.Steps, 100, Now.AddDays(-2)));
        _source.Seed(Value(HealthDataKind.Distance, 80, Now.AddDays(-2)));
        await _dayStore.EnsureCurrentAsync();
        await _sync.SyncAsync(kinds);

        _source.Add(Value(HealthDataKind.Steps, 200, Now.AddHours(-2)));
        _source.Add(Value(HealthDataKind.Distance, 150, Now.AddHours(-2)));
        _samples.RangeQueries.Clear();
        await _sync.SyncAsync(kinds);

        // Each computation reads the stored samples once; per kind it would be twice for the same day.
        Assert.Single(_samples.RangeQueries);
        var today = _days.Days[DateOnly.FromDateTime(Now.UtcDateTime)];
        Assert.Equal(200, today.Steps?.Value);
        Assert.NotNull(today.Distance);
    }

    [Fact]
    public async Task A_training_over_midnight_also_computes_the_next_day()
    {
        var exercise = new HashSet<HealthDataKind> { HealthDataKind.ExerciseSession };
        _source.Granted.Add(HealthDataKind.ExerciseSession);
        await _dayStore.EnsureCurrentAsync();
        await _sync.SyncAsync(exercise);

        _source.Add(Exercise(Utc(2026, 11, 5, 23, 30), TimeSpan.FromHours(1)));
        await _sync.SyncAsync(exercise);

        Assert.Equal(30, _days.Days[new DateOnly(2026, 11, 5)].ActiveMinutes?.Value);
        Assert.Equal(30, _days.Days[new DateOnly(2026, 11, 6)].ActiveMinutes?.Value);
    }
}

public class HealthSettingsStoreTests
{
    private readonly FakeSettingsRepository _settings = new();

    [Fact]
    public async Task Missing_settings_are_the_defaults()
    {
        var settings = await new HealthSettingsStore(_settings).LoadAsync();

        Assert.Equal(HealthSettings.Defaults, settings);
        Assert.True(settings.HeartEnabled);
        Assert.False(settings.Enabled);
    }

    [Fact]
    public async Task Settings_stored_before_the_main_switch_are_off()
    {
        _settings.Values[HealthSettingsStore.SettingsKey] = """{"heartEnabled":true,"preferredOrigins":{"steps":"y"}}""";

        var store = new HealthSettingsStore(_settings);

        Assert.False((await store.LoadAsync()).Enabled);
        Assert.False(await store.IsEnabledAsync());
    }

    [Fact]
    public async Task The_main_switch_round_trips()
    {
        var store = new HealthSettingsStore(_settings);

        await store.SaveAsync(HealthSettings.Defaults with { Enabled = true });

        Assert.True(await store.IsEnabledAsync());
        Assert.Contains("\"enabled\":true", _settings.Values[HealthSettingsStore.SettingsKey]);
        Assert.NotEqual(HealthSettings.Defaults, HealthSettings.Defaults with { Enabled = true });
    }

    [Fact]
    public async Task Settings_round_trip_by_stable_keys()
    {
        var store = new HealthSettingsStore(_settings);
        var settings = new HealthSettings(false, new Dictionary<HealthDataKind, string>
        {
            [HealthDataKind.Steps] = Garmin,
        });

        await store.SaveAsync(settings);

        Assert.Equal(settings, await store.LoadAsync());
        Assert.Equal("""{"heartEnabled":false,"preferredOrigins":{"steps":"com.garmin.android.apps.connectmobile"},"enabled":false}""",
            _settings.Values[HealthSettingsStore.SettingsKey]);
    }

    [Fact]
    public async Task Saving_the_settings_reports_a_change_of_the_health_values()
    {
        var changes = new Neapnote.Core.Storage.HealthValueChanges();
        var store = new HealthSettingsStore(_settings, changes);
        var before = changes.Version;

        await store.SaveAsync(HealthSettings.Defaults);

        Assert.NotEqual(before, changes.Version);
    }

    [Fact]
    public async Task The_access_prompt_state_round_trips_and_resets()
    {
        var store = new HealthSettingsStore(_settings);
        Assert.Equal(HealthAccessPromptState.Empty, await store.LoadAccessPromptAsync());

        await store.SaveAccessPromptAsync(new HealthAccessPromptState(2, new DateOnly(2026, 11, 8)));
        Assert.Equal(new HealthAccessPromptState(2, new DateOnly(2026, 11, 8)), await store.LoadAccessPromptAsync());

        await store.ResetAccessPromptAsync();
        Assert.Equal(HealthAccessPromptState.Empty, await store.LoadAccessPromptAsync());

        _settings.Values[HealthSettingsStore.AccessPromptKey] = "{broken";
        Assert.Equal(HealthAccessPromptState.Empty, await store.LoadAccessPromptAsync());
    }

    [Fact]
    public void Malformed_json_and_unknown_kinds_are_tolerated()
    {
        Assert.Null(HealthSettingsStore.ParseSettings("{not json"));
        var parsed = HealthSettingsStore.ParseSettings("""{"preferredOrigins":{"future":"x","steps":"y","sleepSession":""}}""");

        Assert.Equal(new HealthSettings(true, new Dictionary<HealthDataKind, string> { [HealthDataKind.Steps] = "y" }),
            parsed);
    }
}
