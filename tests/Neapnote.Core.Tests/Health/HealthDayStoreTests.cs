using Neapnote.Core.Health;
using Neapnote.Core.Storage;
using Neapnote.Core.Tests.Fakes;
using static Neapnote.Core.Tests.Health.HealthSamples;

namespace Neapnote.Core.Tests.Health;

public class HealthDayStoreTests
{
    private static readonly DateOnly Day = new(2026, 11, 6);

    private readonly InMemoryHealthSampleRepository _samples = new();
    private readonly FailingDayRepository _days = new();
    private readonly FakeSettingsRepository _settingsRepository = new();
    private readonly HealthSettingsStore _settings;
    private readonly HealthDayStore _store;

    public HealthDayStoreTests()
    {
        _settings = new HealthSettingsStore(_settingsRepository);
        _store = new HealthDayStore(_samples, _days, _settings, new FakeClock(Utc(2026, 11, 6, 12)));
    }

    private static HealthSample Steps(double count, DateOnly day, string origin = Garmin) =>
        Value(HealthDataKind.Steps, count, day.ToDateTime(new TimeOnly(9, 0)).ToUniversalTimeOffset(), origin: origin, day: day);

    private double? StepsOn(DateOnly day) => _days.Inner.Days.GetValueOrDefault(day)?.Steps?.Value;

    [Fact]
    public async Task The_first_check_computes_every_day_and_the_next_one_nothing()
    {
        _samples.Samples.Add(Steps(100, Day.AddDays(-40)));
        _samples.Samples.Add(Steps(200, Day));

        Assert.True(await _store.EnsureCurrentAsync());
        Assert.False(await _store.EnsureCurrentAsync());

        Assert.Equal(100, StepsOn(Day.AddDays(-40)));
        Assert.Equal(200, StepsOn(Day));
        Assert.Equal(2, _days.Inner.Days.Count);
    }

    [Fact]
    public async Task A_refresh_computes_only_the_changed_days()
    {
        _samples.Samples.Add(Steps(100, Day.AddDays(-1)));
        _samples.Samples.Add(Steps(200, Day));
        await _store.EnsureCurrentAsync();
        _samples.Samples.Clear();
        _samples.Samples.Add(Steps(100, Day.AddDays(-1)));
        _samples.Samples.Add(Steps(250, Day));
        _days.Inner.Days[Day.AddDays(-1)] = new HealthDay(Day.AddDays(-1)) { Steps = new HealthValue(1, Garmin) };

        await _store.RefreshAsync([(Day, HealthDataKind.Steps)]);

        Assert.Equal(250, StepsOn(Day));
        Assert.Equal(1, StepsOn(Day.AddDays(-1)));
    }

    [Fact]
    public async Task A_day_whose_samples_were_deleted_loses_its_values()
    {
        _samples.Samples.Add(Steps(200, Day));
        await _store.EnsureCurrentAsync();
        _samples.Samples.Clear();
        _samples.Samples.Add(Steps(1, Day.AddDays(-3)));

        await _store.RefreshAsync([(Day, HealthDataKind.Steps)]);

        Assert.Null(StepsOn(Day));
    }

    [Fact]
    public async Task Choosing_another_source_computes_every_day_again()
    {
        _samples.Samples.Add(Steps(100, Day.AddDays(-20)));
        _samples.Samples.Add(Steps(900, Day.AddDays(-20), Other));
        _samples.Samples.Add(Steps(200, Day));
        await _store.EnsureCurrentAsync();
        Assert.Equal(100, StepsOn(Day.AddDays(-20)));

        await _settings.SaveAsync(new HealthSettings(true, new Dictionary<HealthDataKind, string> { [HealthDataKind.Steps] = Other }));

        Assert.True(await _store.EnsureCurrentAsync());
        Assert.Equal(900, StepsOn(Day.AddDays(-20)));
        // The chosen source has nothing that day: the source with the most data that day counts.
        Assert.Equal(200, StepsOn(Day));
    }

    [Fact]
    public async Task When_automatic_picks_another_source_a_refresh_computes_every_day()
    {
        _samples.Samples.Add(Steps(100, Day.AddDays(-20)));
        _samples.Samples.Add(Steps(100, Day.AddDays(-30)));
        _samples.Samples.Add(Steps(900, Day.AddDays(-20), Other));
        await _store.EnsureCurrentAsync();
        Assert.Equal(100, StepsOn(Day.AddDays(-20)));

        // "Other" now has more days than Garmin and becomes the automatic source.
        _samples.Samples.Add(Steps(10, Day.AddDays(-1), Other));
        _samples.Samples.Add(Steps(20, Day, Other));
        await _store.RefreshAsync([(Day.AddDays(-1), HealthDataKind.Steps), (Day, HealthDataKind.Steps)]);

        Assert.Equal(900, StepsOn(Day.AddDays(-20)));
    }

    private static HealthDay FrozenDay(DateOnly day) => new(day)
    {
        Sleep = new SleepSummary(TimeSpan.FromHours(7), TimeSpan.FromHours(8), new Dictionary<SleepStageKind, TimeSpan>(),
            Utc(2026, 1, 1), Utc(2026, 1, 1, 8), Garmin),
        RestingHeartRate = new HealthValue(52, Garmin),
        Steps = new HealthValue(3000, Garmin),
    };

    [Fact]
    public async Task A_rebuild_leaves_days_without_raw_values_frozen()
    {
        var frozenBefore = Day.AddDays(-400);
        var frozenGap = Day.AddDays(-2);
        var frozenAfter = Day.AddDays(10);
        foreach (var day in new[] { frozenBefore, frozenGap, frozenAfter })
        {
            _days.Inner.Days[day] = FrozenDay(day);
        }

        _samples.Samples.Add(Steps(200, Day.AddDays(-3)));
        _samples.Samples.Add(Steps(300, Day));
        var before = _days.Inner.Days.ToDictionary(p => p.Key, p => p.Value);

        await _store.EnsureCurrentAsync();

        Assert.Equal([frozenBefore, Day.AddDays(-3), frozenGap, Day, frozenAfter], _days.Inner.Days.Keys);
        // Not even written again.
        Assert.All(before, p => Assert.Same(p.Value, _days.Inner.Days[p.Key]));
    }

    [Fact]
    public async Task Without_any_raw_values_a_rebuild_leaves_every_day()
    {
        _days.Inner.Days[Day] = FrozenDay(Day);

        Assert.True(await _store.EnsureCurrentAsync());

        Assert.Equal(FrozenDay(Day).Steps, _days.Inner.Days[Day].Steps);
    }

    [Fact]
    public async Task A_raw_value_of_one_kind_recomputes_only_that_field_of_a_frozen_day()
    {
        _days.Inner.Days[Day] = FrozenDay(Day);
        await _store.EnsureCurrentAsync();
        var frozen = _days.Inner.Days[Day];

        // A late steps record arrives for the frozen day (another app, Health Connect's own restore).
        await _samples.ApplyAsync(HealthDataKind.Steps, [Steps(12, Day)], [], null);
        await _store.RefreshAsync([(Day, HealthDataKind.Steps)]);

        var day = _days.Inner.Days[Day];
        Assert.Equal(12, day.Steps?.Value);
        Assert.Same(frozen.Sleep, day.Sleep);
        Assert.Equal(frozen.RestingHeartRate, day.RestingHeartRate);
    }

    [Fact]
    public async Task A_full_rebuild_also_recomputes_only_the_covered_field()
    {
        _days.Inner.Days[Day] = FrozenDay(Day);
        _samples.Samples.Add(Steps(12, Day));

        await _store.EnsureCurrentAsync();

        var day = _days.Inner.Days[Day];
        Assert.Equal(12, day.Steps?.Value);
        Assert.Equal(new HealthValue(52, Garmin), day.RestingHeartRate);
        Assert.NotNull(day.Sleep);
    }

    [Fact]
    public async Task Removing_the_last_raw_value_of_a_kind_empties_only_its_field()
    {
        var steps = Steps(12, Day);
        _days.Inner.Days[Day] = FrozenDay(Day);
        _samples.Samples.Add(steps);
        await _store.EnsureCurrentAsync();

        _samples.Samples.Remove(steps);
        await _store.RefreshAsync([(Day, HealthDataKind.Steps)]);

        Assert.Null(StepsOn(Day));
        Assert.Equal(new HealthValue(52, Garmin), _days.Inner.Days[Day].RestingHeartRate);
    }

    [Fact]
    public async Task A_day_left_without_any_value_loses_its_row()
    {
        var steps = Steps(12, Day);
        _samples.Samples.Add(steps);
        await _store.EnsureCurrentAsync();

        _samples.Samples.Remove(steps);
        await _store.RefreshAsync([(Day, HealthDataKind.Steps)]);

        Assert.Empty(_days.Inner.Days);
    }

    [Fact]
    public async Task A_training_covers_the_active_minutes_of_the_next_day_only()
    {
        var next = Day.AddDays(1);
        _days.Inner.Days[next] = FrozenDay(next) with { ActiveMinutes = new HealthValue(5, Garmin) };
        // 23:00 to 01:00 UTC; the test zone is UTC.
        _samples.Samples.Add(Exercise(Day.ToDateTime(new TimeOnly(23, 0)).ToUniversalTimeOffset(), TimeSpan.FromHours(2), day: Day));

        await _store.EnsureCurrentAsync();

        Assert.Equal(60, _days.Inner.Days[Day].ActiveMinutes?.Value);
        Assert.Equal(60, _days.Inner.Days[next].ActiveMinutes?.Value);
        Assert.Equal(3000, StepsOn(next));
        Assert.NotNull(_days.Inner.Days[next].Sleep);
    }

    [Fact]
    public async Task A_new_computation_version_leaves_frozen_fields_as_they_were()
    {
        _days.Inner.Days[Day] = FrozenDay(Day);
        _samples.Samples.Add(Steps(12, Day.AddDays(-1)));
        await _store.EnsureCurrentAsync();
        // Another stored version: the next check computes everything that can be computed.
        await _settings.SaveDayBasisAsync(new HealthDayBasis(HealthDayStore.ComputationVersion - 1,
            new Dictionary<HealthDataKind, string>()));

        Assert.True(await _store.EnsureCurrentAsync());

        Assert.Equal(FrozenDay(Day).Steps, _days.Inner.Days[Day].Steps);
        Assert.Equal(12, StepsOn(Day.AddDays(-1)));
    }

    [Fact]
    public async Task A_failed_refresh_leads_to_a_full_rebuild_at_the_next_check()
    {
        _samples.Samples.Add(Steps(200, Day));
        await _store.EnsureCurrentAsync();
        _days.FailNext = true;

        await Assert.ThrowsAsync<IOException>(() => _store.RefreshAsync([(Day, HealthDataKind.Steps)]));

        Assert.True(await _store.EnsureCurrentAsync());
    }

    [Fact]
    public async Task A_rebuild_reports_its_start_and_end()
    {
        var seen = new List<bool>();
        _store.RebuildingChanged += () => seen.Add(_store.IsRebuilding);

        await _store.EnsureCurrentAsync();
        await _store.RefreshAsync([(Day, HealthDataKind.Steps)]);

        Assert.Equal([true, false], seen);
    }

    [Fact]
    public async Task Clearing_removes_the_days_and_the_basis()
    {
        _samples.Samples.Add(Steps(200, Day));
        await _store.EnsureCurrentAsync();

        _samples.Samples.Clear();
        await _store.ClearAsync();

        Assert.Empty(_days.Inner.Days);
        Assert.Null(await _settings.LoadDayBasisAsync());
    }

    [Fact]
    public async Task An_unreadable_basis_counts_as_missing()
    {
        await _store.EnsureCurrentAsync();
        _settingsRepository.MakeUnreadable(HealthSettingsStore.DayBasisKey);

        Assert.True(await _store.EnsureCurrentAsync());
    }

    [Fact]
    public void Changed_days_become_runs_of_at_most_a_chunk()
    {
        var days = new[] { Day, Day.AddDays(1), Day.AddDays(3), Day.AddDays(1) }
            .Concat(Enumerable.Range(10, HealthDayStore.ChunkDays + 1).Select(Day.AddDays));

        var runs = HealthDayStore.Runs(days).ToList();

        Assert.Equal(
        [
            (Day, Day.AddDays(1)),
            (Day.AddDays(3), Day.AddDays(3)),
            (Day.AddDays(10), Day.AddDays(10 + HealthDayStore.ChunkDays - 1)),
            (Day.AddDays(10 + HealthDayStore.ChunkDays), Day.AddDays(10 + HealthDayStore.ChunkDays)),
        ], runs);
    }

    /// <summary>The in-memory repository, failing the next write on request.</summary>
    private sealed class FailingDayRepository : IHealthDayRepository
    {
        public InMemoryHealthDayRepository Inner { get; } = new();

        public bool FailNext { get; set; }

        public Task<HealthDayQueryResult> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
            Inner.GetRangeAsync(from, to, cancellationToken);

        public Task WriteDaysAsync(IReadOnlyList<HealthDay> days, CancellationToken cancellationToken = default)
        {
            if (FailNext)
            {
                FailNext = false;
                throw new IOException("disk full");
            }

            return Inner.WriteDaysAsync(days, cancellationToken);
        }

        public Task<int> DeleteAllAsync(CancellationToken cancellationToken = default) => Inner.DeleteAllAsync(cancellationToken);
    }
}

internal static class DateTimeTestExtensions
{
    public static DateTimeOffset ToUniversalTimeOffset(this DateTime value) => new(value, TimeSpan.Zero);
}
