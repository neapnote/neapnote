using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Storage;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.CheckIn;

public class CrashServiceTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    private readonly EntryChanges _changes = new();
    private readonly InMemoryEntryRepository _repository;

    // 2026-10-28 10:20:45 UTC = 11:20 in Berlin (CET, UTC+1).
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 10, 28, 10, 20, 45, TimeSpan.Zero), Berlin);

    public CrashServiceTests()
    {
        _repository = new InMemoryEntryRepository(_changes);
    }

    private CrashService CreateService() => new(_repository, _clock, _changes);

    private static DateTimeOffset Utc(int month, int day, int hour, int minute = 0) =>
        new(2026, month, day, hour, minute, 0, TimeSpan.Zero);

    private async Task<Entry> SeedAsync(DateTimeOffset start, DateTimeOffset? end = null, int? severity = null)
    {
        var result = await CreateService().SaveAsync(null, new CrashPayload { StartUtc = start, EndUtc = end, Severity = severity });
        Assert.Equal(CrashResult.Saved, result.Result);
        return result.Entry!;
    }

    [Fact]
    public async Task Start_sets_the_beginning_to_now_rounded_down_to_the_minute_and_nothing_else()
    {
        var result = await CreateService().StartAsync();

        Assert.Equal(CrashResult.Saved, result.Result);
        var payload = CrashService.PayloadOf(result.Entry!);
        Assert.Equal(Utc(10, 28, 10, 20), payload.StartUtc);
        Assert.Null(payload.EndUtc);
        Assert.Null(payload.Severity);
        Assert.Null(payload.SuspectedTrigger);
        Assert.Equal(new DateOnly(2026, 10, 28), result.Entry!.Day);
    }

    [Fact]
    public async Task Start_twice_returns_the_running_crash_and_stores_one()
    {
        var service = CreateService();

        var first = await service.StartAsync();
        _clock.Advance(TimeSpan.FromSeconds(2));
        var second = await service.StartAsync();

        Assert.Equal(first.Entry!.Id, second.Entry!.Id);
        Assert.Single(_repository.Entries);
    }

    [Fact]
    public async Task Two_simultaneous_starts_store_one_crash()
    {
        var service = CreateService();

        await Task.WhenAll(service.StartAsync(), service.StartAsync(), service.StartAsync());

        Assert.Single(_repository.Entries);
    }

    [Fact]
    public async Task End_sets_the_end_to_now_and_is_never_before_the_beginning()
    {
        var service = CreateService();
        var started = await service.StartAsync();
        _clock.Advance(TimeSpan.FromHours(3));

        var ended = await service.EndAsync(started.Entry!.Id);

        Assert.Equal(CrashResult.Saved, ended.Result);
        Assert.Equal(Utc(10, 28, 13, 20), CrashService.PayloadOf(ended.Entry!).EndUtc);
    }

    [Fact]
    public async Task End_in_the_same_minute_gives_an_empty_but_valid_crash()
    {
        var service = CreateService();
        var started = await service.StartAsync();

        var ended = await service.EndAsync(started.Entry!.Id);

        var payload = CrashService.PayloadOf(ended.Entry!);
        Assert.Equal(CrashResult.Saved, ended.Result);
        Assert.Equal(payload.StartUtc, payload.EndUtc);
    }

    [Fact]
    public async Task A_new_crash_may_begin_exactly_when_the_previous_one_ended()
    {
        var service = CreateService();
        var started = await service.StartAsync();
        var ended = await service.EndAsync(started.Entry!.Id);

        var second = await service.StartAsync();

        Assert.Equal(CrashResult.Saved, second.Result);
        Assert.NotEqual(ended.Entry!.Id, second.Entry!.Id);
        Assert.Equal(2, _repository.Entries.Count);
    }

    [Fact]
    public async Task Ending_twice_keeps_the_first_end()
    {
        var service = CreateService();
        var started = await service.StartAsync();
        _clock.Advance(TimeSpan.FromMinutes(5));
        var first = await service.EndAsync(started.Entry!.Id);
        var updated = _repository.Entries[started.Entry.Id].UpdatedUtc;
        _clock.Advance(TimeSpan.FromMinutes(5));

        var second = await service.EndAsync(started.Entry.Id);

        Assert.Equal(CrashResult.Saved, second.Result);
        Assert.Equal(CrashService.PayloadOf(first.Entry!).EndUtc, CrashService.PayloadOf(second.Entry!).EndUtc);
        Assert.Equal(updated, _repository.Entries[started.Entry.Id].UpdatedUtc);
    }

    [Fact]
    public async Task After_the_clock_was_set_back_a_crash_can_be_ended_and_changed()
    {
        var service = CreateService();
        var started = await service.StartAsync();
        var start = CrashService.PayloadOf(started.Entry!).StartUtc;
        _clock.Advance(TimeSpan.FromHours(-1));

        var changed = await service.SaveAsync(started.Entry!.Id, new CrashPayload { StartUtc = start, Severity = 6 });
        var ended = await service.EndAsync(started.Entry.Id);

        Assert.Equal(CrashResult.Saved, changed.Result);
        Assert.Equal(CrashResult.Saved, ended.Result);
        Assert.Equal(start, CrashService.PayloadOf(ended.Entry!).EndUtc);
        Assert.Equal(6, CrashService.PayloadOf(ended.Entry!).Severity);
    }

    [Fact]
    public async Task A_changed_time_in_the_future_stays_refused_after_the_clock_was_set_back()
    {
        var service = CreateService();
        var started = await service.StartAsync();
        var start = CrashService.PayloadOf(started.Entry!).StartUtc!.Value;
        _clock.Advance(TimeSpan.FromHours(-1));

        var movedStart = await service.SaveAsync(started.Entry!.Id, new CrashPayload { StartUtc = start.AddMinutes(1) });
        var futureEnd = await service.SaveAsync(started.Entry.Id, new CrashPayload { StartUtc = start, EndUtc = start.AddMinutes(1) });

        Assert.Equal(CrashResult.StartInFuture, movedStart.Result);
        Assert.Equal(CrashResult.EndInFuture, futureEnd.Result);
    }

    [Fact]
    public async Task Validating_applies_the_rules_and_stores_nothing()
    {
        var other = await SeedAsync(Utc(10, 20, 8), Utc(10, 20, 12));
        var service = CreateService();

        var valid = await service.ValidateAsync(null, new CrashPayload { StartUtc = Utc(10, 21, 8), EndUtc = Utc(10, 21, 9) });
        var overlap = await service.ValidateAsync(null, new CrashPayload { StartUtc = Utc(10, 20, 9), EndUtc = Utc(10, 20, 10) });
        var itself = await service.ValidateAsync(other.Id, new CrashPayload { StartUtc = Utc(10, 20, 9), EndUtc = Utc(10, 20, 10) });
        var unknown = await service.ValidateAsync(Guid.NewGuid(), new CrashPayload { StartUtc = Utc(10, 20, 9) });

        Assert.Equal(CrashResult.Valid, valid.Result);
        Assert.Equal((CrashResult.Overlap, other.Id), (overlap.Result, overlap.Conflict!.Id));
        Assert.Equal(CrashResult.Valid, itself.Result);
        Assert.Equal(CrashResult.NotFound, unknown.Result);
        Assert.Single(_repository.Entries);
    }

    [Fact]
    public async Task End_of_an_unknown_crash_is_not_found()
    {
        var result = await CreateService().EndAsync(Guid.NewGuid());

        Assert.Equal(CrashResult.NotFound, result.Result);
    }

    [Fact]
    public async Task End_before_the_beginning_is_rejected()
    {
        var result = await CreateService().SaveAsync(null,
            new CrashPayload { StartUtc = Utc(10, 28, 8), EndUtc = Utc(10, 28, 7) });

        Assert.Equal(CrashResult.EndBeforeStart, result.Result);
        Assert.Empty(_repository.Entries);
    }

    [Fact]
    public async Task Beginning_in_the_future_is_rejected()
    {
        var result = await CreateService().SaveAsync(null, new CrashPayload { StartUtc = Utc(10, 28, 10, 21) });

        Assert.Equal(CrashResult.StartInFuture, result.Result);
    }

    [Fact]
    public async Task End_in_the_future_is_rejected()
    {
        var result = await CreateService().SaveAsync(null,
            new CrashPayload { StartUtc = Utc(10, 28, 8), EndUtc = Utc(10, 28, 10, 21) });

        Assert.Equal(CrashResult.EndInFuture, result.Result);
    }

    [Fact]
    public async Task A_missing_beginning_or_a_too_long_text_is_invalid()
    {
        var service = CreateService();

        Assert.Equal(CrashResult.Invalid, (await service.SaveAsync(null, new CrashPayload())).Result);
        Assert.Equal(CrashResult.Invalid, (await service.SaveAsync(null,
            new CrashPayload { StartUtc = Utc(10, 28, 8), SuspectedTrigger = new string('x', 501) })).Result);
        Assert.Empty(_repository.Entries);
    }

    [Fact]
    public async Task Overlapping_a_finished_crash_is_rejected_in_every_position()
    {
        await SeedAsync(Utc(10, 20, 8), Utc(10, 20, 12));

        foreach (var (start, end) in new[]
                 {
                     (Utc(10, 20, 6), Utc(10, 20, 9)),   // reaches into it from before
                     (Utc(10, 20, 11), Utc(10, 20, 14)), // reaches out of it
                     (Utc(10, 20, 9), Utc(10, 20, 10)),  // inside
                     (Utc(10, 20, 6), Utc(10, 20, 14)),  // around
                 })
        {
            var result = await CreateService().SaveAsync(null, new CrashPayload { StartUtc = start, EndUtc = end });
            Assert.Equal(CrashResult.Overlap, result.Result);
        }

        Assert.Single(_repository.Entries);
    }

    [Fact]
    public async Task A_refused_change_names_the_crash_it_collides_with()
    {
        var finished = await SeedAsync(Utc(10, 20, 8), Utc(10, 20, 12));
        var running = await SeedAsync(Utc(10, 25, 8));

        var overlap = await CreateService().SaveAsync(null,
            new CrashPayload { StartUtc = Utc(10, 20, 11), EndUtc = Utc(10, 20, 14) });
        var later = await CreateService().SaveAsync(null, new CrashPayload { StartUtc = Utc(10, 19, 8) });
        var another = await CreateService().SaveAsync(null, new CrashPayload { StartUtc = Utc(10, 26, 8) });

        Assert.Equal((CrashResult.Overlap, finished.Id), (overlap.Result, overlap.Conflict!.Id));
        Assert.Equal((CrashResult.AnotherRunning, running.Id), (later.Result, later.Conflict!.Id));
        Assert.Equal((CrashResult.AnotherRunning, running.Id), (another.Result, another.Conflict!.Id));
        Assert.Null((await CreateService().SaveAsync(null, new CrashPayload { StartUtc = Utc(10, 21, 8), EndUtc = Utc(10, 21, 9) })).Conflict);
    }

    [Fact]
    public async Task A_crash_without_an_end_names_the_later_crash()
    {
        var laterCrash = await SeedAsync(Utc(10, 25, 8), Utc(10, 25, 12));

        var result = await CreateService().SaveAsync(null, new CrashPayload { StartUtc = Utc(10, 20, 8) });

        Assert.Equal((CrashResult.LaterCrashExists, laterCrash.Id), (result.Result, result.Conflict!.Id));
    }

    [Fact]
    public async Task Crashes_that_only_touch_are_allowed_on_both_sides()
    {
        await SeedAsync(Utc(10, 20, 8), Utc(10, 20, 12));

        var before = await CreateService().SaveAsync(null, new CrashPayload { StartUtc = Utc(10, 20, 6), EndUtc = Utc(10, 20, 8) });
        var after = await CreateService().SaveAsync(null, new CrashPayload { StartUtc = Utc(10, 20, 12), EndUtc = Utc(10, 20, 13) });

        Assert.Equal(CrashResult.Saved, before.Result);
        Assert.Equal(CrashResult.Saved, after.Result);
    }

    [Fact]
    public async Task Several_crashes_on_one_day_are_allowed_when_they_do_not_overlap()
    {
        await SeedAsync(Utc(10, 20, 6), Utc(10, 20, 8));
        await SeedAsync(Utc(10, 20, 12), Utc(10, 20, 14));

        var day = await CreateService().CrashesOverlappingAsync(new DateOnly(2026, 10, 20));

        Assert.Equal(2, day.Count);
    }

    [Fact]
    public async Task A_crash_without_an_end_is_rejected_when_a_later_one_exists()
    {
        await SeedAsync(Utc(10, 25, 8), Utc(10, 25, 12));

        var result = await CreateService().SaveAsync(null, new CrashPayload { StartUtc = Utc(10, 20, 8) });

        Assert.Equal(CrashResult.LaterCrashExists, result.Result);
    }

    [Fact]
    public async Task A_crash_without_an_end_is_allowed_after_all_finished_crashes()
    {
        await SeedAsync(Utc(10, 20, 8), Utc(10, 20, 12));

        var result = await CreateService().SaveAsync(null, new CrashPayload { StartUtc = Utc(10, 25, 8) });

        Assert.Equal(CrashResult.Saved, result.Result);
    }

    [Fact]
    public async Task Only_one_crash_may_be_running()
    {
        await SeedAsync(Utc(10, 25, 8));

        var result = await CreateService().SaveAsync(null, new CrashPayload { StartUtc = Utc(10, 26, 8) });

        Assert.Equal(CrashResult.AnotherRunning, result.Result);
    }

    [Fact]
    public async Task A_finished_crash_may_not_reach_into_a_running_one()
    {
        await SeedAsync(Utc(10, 25, 8));

        var overlapping = await CreateService().SaveAsync(null,
            new CrashPayload { StartUtc = Utc(10, 24, 8), EndUtc = Utc(10, 25, 9) });
        var before = await CreateService().SaveAsync(null,
            new CrashPayload { StartUtc = Utc(10, 24, 8), EndUtc = Utc(10, 25, 8) });

        Assert.Equal(CrashResult.Overlap, overlapping.Result);
        Assert.Equal(CrashResult.Saved, before.Result);
    }

    [Fact]
    public async Task Changing_a_crash_does_not_collide_with_itself()
    {
        var crash = await SeedAsync(Utc(10, 20, 8), Utc(10, 20, 12));

        var result = await CreateService().SaveAsync(crash.Id,
            new CrashPayload { StartUtc = Utc(10, 20, 9), EndUtc = Utc(10, 20, 13), Severity = 6 });

        Assert.Equal(CrashResult.Saved, result.Result);
        Assert.Single(_repository.Entries);
        Assert.Equal(6, CrashService.PayloadOf(_repository.Entries[crash.Id]).Severity);
    }

    [Fact]
    public async Task Saving_an_unknown_id_is_not_found()
    {
        var result = await CreateService().SaveAsync(Guid.NewGuid(), new CrashPayload { StartUtc = Utc(10, 20, 8) });

        Assert.Equal(CrashResult.NotFound, result.Result);
    }

    [Fact]
    public async Task The_day_of_an_entry_is_the_local_day_of_its_beginning()
    {
        // 23:30 UTC on the 20th is 01:30 on the 21st in Berlin (summer time).
        var crash = await SeedAsync(Utc(10, 20, 23, 30), Utc(10, 21, 3));

        Assert.Equal(new DateOnly(2026, 10, 21), crash.Day);
    }

    [Fact]
    public async Task Correcting_the_beginning_to_another_day_keeps_the_id_and_moves_the_day()
    {
        var crash = await SeedAsync(Utc(10, 20, 8), Utc(10, 20, 12));

        // Correct across midnight: now the crash began in the evening of the 19th (local).
        var result = await CreateService().SaveAsync(crash.Id,
            new CrashPayload { StartUtc = Utc(10, 19, 21), EndUtc = Utc(10, 20, 12) });

        Assert.Equal(CrashResult.Saved, result.Result);
        var stored = Assert.Single(_repository.Entries.Values);
        Assert.Equal(crash.Id, stored.Id);
        Assert.Equal(new DateOnly(2026, 10, 19), stored.Day);
        Assert.Equal(crash.CreatedUtc, stored.CreatedUtc);
    }

    [Fact]
    public async Task A_multi_day_crash_touches_every_day_it_spans_and_a_running_one_every_day_until_today()
    {
        await SeedAsync(Utc(10, 20, 10), Utc(10, 23, 10));
        await SeedAsync(Utc(10, 26, 10));
        var service = CreateService();

        foreach (var day in new[] { 20, 21, 22, 23 })
        {
            Assert.Single(await service.CrashesOverlappingAsync(new DateOnly(2026, 10, day)));
        }

        Assert.Empty(await service.CrashesOverlappingAsync(new DateOnly(2026, 10, 19)));
        Assert.Empty(await service.CrashesOverlappingAsync(new DateOnly(2026, 10, 24)));
        Assert.Empty(await service.CrashesOverlappingAsync(new DateOnly(2026, 10, 25)));
        foreach (var day in new[] { 26, 27, 28 })
        {
            Assert.Single(await service.CrashesOverlappingAsync(new DateOnly(2026, 10, day)));
        }
    }

    [Fact]
    public async Task A_crash_ending_at_midnight_does_not_touch_the_next_day()
    {
        // 22:00 UTC on the 20th is 00:00 on the 21st in Berlin (still summer time).
        await SeedAsync(Utc(10, 20, 10), Utc(10, 20, 22));

        var service = CreateService();

        Assert.Single(await service.CrashesOverlappingAsync(new DateOnly(2026, 10, 20)));
        Assert.Empty(await service.CrashesOverlappingAsync(new DateOnly(2026, 10, 21)));
    }

    [Fact]
    public async Task Day_boundaries_follow_the_clock_change()
    {
        // Berlin goes back on 2026-10-25: that local day has 25 hours (22:00 UTC on the 24th until 23:00 UTC on the 25th).
        await SeedAsync(Utc(10, 25, 22, 30), Utc(10, 25, 22, 45));
        var service = CreateService();

        Assert.Single(await service.CrashesOverlappingAsync(new DateOnly(2026, 10, 25)));
        Assert.Empty(await service.CrashesOverlappingAsync(new DateOnly(2026, 10, 26)));
    }

    [Fact]
    public async Task Crashes_are_sorted_by_beginning_even_when_entered_later()
    {
        var late = await SeedAsync(Utc(10, 22, 8), Utc(10, 22, 9));
        var early = await SeedAsync(Utc(10, 21, 8), Utc(10, 21, 9));

        var list = await CreateService().GetAllAsync();

        Assert.Equal([early.Id, late.Id], list.Crashes.Select(c => c.Id));
    }

    [Fact]
    public async Task Running_finds_the_crash_without_an_end()
    {
        await SeedAsync(Utc(10, 20, 8), Utc(10, 20, 9));
        var running = await SeedAsync(Utc(10, 25, 8));

        Assert.Equal(running.Id, (await CreateService().GetRunningAsync())!.Id);
    }

    [Fact]
    public async Task Running_is_null_without_a_running_crash()
    {
        await SeedAsync(Utc(10, 20, 8), Utc(10, 20, 9));

        Assert.Null(await CreateService().GetRunningAsync());
    }

    [Fact]
    public async Task Delete_removes_the_crash()
    {
        var crash = await SeedAsync(Utc(10, 20, 8), Utc(10, 20, 9));

        Assert.True(await CreateService().DeleteAsync(crash.Id));
        Assert.Empty(_repository.Entries);
        Assert.False(await CreateService().DeleteAsync(crash.Id));
    }

    [Fact]
    public async Task Readers_at_the_same_time_share_one_load()
    {
        var service = CreateService();
        await SeedAsync(Utc(10, 27, 8), Utc(10, 27, 12));
        var before = _repository.ModuleQueries;

        await Task.WhenAll(
            service.GetRunningAsync(),
            service.CrashesOverlappingAsync(new DateOnly(2026, 10, 27)),
            service.GetAllAsync());

        Assert.Equal(1, _repository.ModuleQueries - before);
    }

    [Fact]
    public async Task A_change_of_the_entries_loads_again()
    {
        var service = CreateService();
        Assert.Empty((await service.GetAllAsync()).Crashes);

        // Stored behind the service's back; only the change count tells it.
        var crash = Entry.Create(new DateOnly(2026, 10, 27), new CrashPayload { StartUtc = Utc(10, 27, 8) }, _clock);
        _repository.Entries[crash.Id] = crash;
        Assert.Empty((await service.GetAllAsync()).Crashes);

        _changes.Notify();
        Assert.Single((await service.GetAllAsync()).Crashes);
    }

    [Fact]
    public async Task A_save_is_seen_by_the_next_read()
    {
        var service = CreateService();
        Assert.Null(await service.GetRunningAsync());

        var started = await service.StartAsync();

        Assert.Equal(started.Entry!.Id, (await service.GetRunningAsync())!.Id);
    }

    [Fact]
    public async Task The_overlap_check_sees_a_crash_that_was_just_stored_even_before_the_count_moves_on()
    {
        var service = CreateService();
        Assert.Empty((await service.GetAllAsync()).Crashes);

        // Not yet counted, so the shared load still holds the empty list: the check must read afresh.
        var stored = Entry.Create(new DateOnly(2026, 10, 27), new CrashPayload { StartUtc = Utc(10, 27, 8), EndUtc = Utc(10, 27, 12) }, _clock);
        _repository.Entries[stored.Id] = stored;

        var check = await service.ValidateAsync(null, new CrashPayload { StartUtc = Utc(10, 27, 10), EndUtc = Utc(10, 27, 14) });
        var save = await service.SaveAsync(null, new CrashPayload { StartUtc = Utc(10, 27, 10), EndUtc = Utc(10, 27, 14) });

        Assert.Equal(CrashResult.Overlap, check.Result);
        Assert.Equal(stored.Id, check.Conflict!.Id);
        Assert.Equal(CrashResult.Overlap, save.Result);
    }

    [Fact]
    public async Task Start_and_end_read_the_stored_crashes_afresh()
    {
        var service = CreateService();
        Assert.Null(await service.GetRunningAsync());

        // A running crash the shared load does not know yet: start returns it, end finds it.
        var running = Entry.Create(new DateOnly(2026, 10, 28), new CrashPayload { StartUtc = Utc(10, 28, 8) }, _clock);
        _repository.Entries[running.Id] = running;

        var started = await service.StartAsync();
        Assert.Equal(running.Id, started.Entry!.Id);
        Assert.Single(_repository.Entries);

        var ended = await service.EndAsync(running.Id);
        Assert.Equal(CrashResult.Saved, ended.Result);
        Assert.Equal(Utc(10, 28, 10, 20), CrashService.PayloadOf(ended.Entry!).EndUtc);
    }

    [Fact]
    public async Task A_failed_load_is_not_kept()
    {
        var service = CreateService();
        await SeedAsync(Utc(10, 27, 8), Utc(10, 27, 12));
        _repository.FailModuleWith = new InvalidOperationException();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetAllAsync());

        _repository.FailModuleWith = null;
        Assert.Single((await service.GetAllAsync()).Crashes);
    }

    [Fact]
    public async Task The_count_of_unreadable_entries_is_kept_in_the_shared_load()
    {
        var service = CreateService();
        _repository.Unreadable = 2;

        Assert.Equal(2, (await service.GetAllAsync()).SkippedCount);
        Assert.Equal(2, (await service.GetAllAsync()).SkippedCount);
        Assert.Equal(1, _repository.ModuleQueries);
    }

    [Fact]
    public async Task The_shared_list_cannot_be_changed_by_a_caller()
    {
        await SeedAsync(Utc(10, 27, 8), Utc(10, 27, 12));

        var list = (await CreateService().GetAllAsync()).Crashes;

        Assert.False(list is IList<Entry> { IsReadOnly: false });
    }
}
