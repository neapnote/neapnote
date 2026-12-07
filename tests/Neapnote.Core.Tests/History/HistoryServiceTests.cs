using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.History;
using Neapnote.Core.Storage;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.History;

public class HistoryServiceTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private readonly InMemoryEntryRepository _repository = new();
    private readonly EntryChanges _changes = new();
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 10, 28, 10, 0, 0, TimeSpan.Zero), Berlin);

    private static DateOnly D(int m, int d) => new(2026, m, d);

    private Entry Energy(DateOnly day, int overall)
    {
        var entry = Entry.Create(day, new EnergyPayload { Overall = overall }, _clock);
        _repository.Entries[entry.Id] = entry;
        return entry;
    }

    private Entry Crash(DateOnly start, DateOnly? end = null)
    {
        var payload = new CrashPayload
        {
            StartUtc = LocalTime.ToUtc(start, new TimeOnly(9, 0), Berlin),
            EndUtc = end is { } e ? LocalTime.ToUtc(e, new TimeOnly(15, 0), Berlin) : null,
        };
        var entry = Entry.Create(start, payload, _clock);
        _repository.Entries[entry.Id] = entry;
        return entry;
    }

    [Fact]
    public async Task Loading_a_period_takes_one_query()
    {
        Energy(D(10, 20), 3);

        await new HistoryService(_repository, _clock, _changes).LoadAsync(D(10, 1), D(10, 28));

        Assert.Equal(1, _repository.RangeWithModuleQueries);
    }

    [Fact]
    public async Task A_crash_that_began_before_the_period_is_found_and_other_old_entries_are_not()
    {
        var old = Crash(D(8, 1), D(10, 3));
        Energy(D(8, 1), 2);
        var inside = Energy(D(10, 5), 4);

        var window = await new HistoryService(_repository, _clock, _changes).LoadAsync(D(10, 1), D(10, 28));

        Assert.Equal([old.Id], window.Crashes.Select(c => c.Id));
        Assert.Equal([inside.Id], window.Entries.Select(e => e.Id));
        Assert.Single(window.SpansIn(D(10, 1), D(10, 28), _clock.UtcNow, Berlin));
    }

    [Fact]
    public async Task A_crash_ending_before_the_period_does_not_reach_into_it()
    {
        Crash(D(8, 1), D(8, 3));

        var window = await new HistoryService(_repository, _clock, _changes).LoadAsync(D(10, 1), D(10, 28));

        Assert.Empty(window.SpansIn(D(10, 1), D(10, 28), _clock.UtcNow, Berlin));
    }

    [Fact]
    public async Task The_skipped_count_comes_straight_from_the_single_query()
    {
        _repository.Unreadable = 1;

        var window = await new HistoryService(_repository, _clock, _changes).LoadAsync(D(10, 1), D(10, 28));

        Assert.Equal(1, window.SkippedCount);
    }

    [Fact]
    public async Task Recent_loads_ninety_days_ending_today()
    {
        var window = await new HistoryService(_repository, _clock, _changes).LoadRecentAsync();

        Assert.Equal(D(10, 28), window.To);
        Assert.Equal(90, window.To.DayNumber - window.From.DayNumber + 1);
    }

    [Fact]
    public async Task A_slice_cuts_the_loaded_window_without_another_query()
    {
        var recent = Energy(D(10, 25), 3);
        Energy(D(9, 1), 2);
        var crash = Crash(D(9, 1), D(9, 2));
        var window = await new HistoryService(_repository, _clock, _changes).LoadRecentAsync();

        var week = window.Slice(D(10, 22), D(10, 28));

        Assert.Equal([recent.Id], week.Entries.Select(e => e.Id));
        Assert.Equal([crash.Id], week.Crashes.Select(c => c.Id));
        Assert.Equal(1, _repository.RangeWithModuleQueries);
        Assert.True(window.Covers(D(10, 22), D(10, 28)));
        Assert.False(window.Covers(D(1, 1), D(10, 28)));
    }

    [Fact]
    public async Task A_failing_store_lets_the_exception_through()
    {
        _repository.FailWith = new InvalidOperationException();

        await Assert.ThrowsAsync<InvalidOperationException>(() => new HistoryService(_repository, _clock, _changes).LoadRecentAsync());
    }

    [Fact]
    public async Task Opening_the_history_again_without_a_change_reads_nothing()
    {
        Energy(D(10, 20), 3);
        var service = new HistoryService(_repository, _clock, _changes);

        var first = await service.LoadRecentAsync();
        var second = await service.LoadRecentAsync();

        Assert.Same(first, second);
        Assert.Equal(1, _repository.RangeWithModuleQueries);
    }

    [Fact]
    public async Task A_saved_entry_reads_the_recent_days_again()
    {
        var service = new HistoryService(_repository, _clock, _changes);
        await service.LoadRecentAsync();

        var entry = Energy(D(10, 27), 4);
        _changes.Notify();
        var window = await service.LoadRecentAsync();

        Assert.Contains(entry.Id, window.Entries.Select(e => e.Id));
    }

    [Fact]
    public async Task A_new_day_reads_the_recent_days_again()
    {
        var service = new HistoryService(_repository, _clock, _changes);
        await service.LoadRecentAsync();

        _clock.Advance(TimeSpan.FromDays(1));
        var window = await service.LoadRecentAsync();

        Assert.Equal(D(10, 29), window.To);
    }
}
