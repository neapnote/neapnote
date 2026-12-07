using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Storage;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.CheckIn;

public class ModuleEntryServiceTests
{
    private static readonly DateOnly Day = new(2026, 10, 5);

    private readonly EntryChanges _changes = new();
    private readonly InMemoryEntryRepository _repository;
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 10, 5, 8, 0, 0, TimeSpan.Zero));

    public ModuleEntryServiceTests()
    {
        _repository = new InMemoryEntryRepository(_changes);
    }

    private ModuleEntryService CreateService() => new(_repository, _clock, _changes);

    [Fact]
    public async Task First_save_creates_and_second_updates_the_same_entry()
    {
        var service = CreateService();

        var first = await service.SaveAsync(Day, new EnergyPayload { Overall = 2 });
        _clock.Advance(TimeSpan.FromMinutes(1));
        var second = await service.SaveAsync(Day, new EnergyPayload { Overall = 4 });

        Assert.Equal(SaveOutcome.Created, first);
        Assert.Equal(SaveOutcome.Updated, second);
        var entry = Assert.Single(_repository.Entries.Values);
        Assert.Equal(4, ((EnergyPayload)entry.Payload).Overall);
        Assert.True(entry.UpdatedUtc > entry.CreatedUtc);
    }

    [Fact]
    public async Task Empty_payload_deletes_the_entry()
    {
        var service = CreateService();
        await service.SaveAsync(Day, new StrainPayload { Overall = 0 });

        var outcome = await service.SaveAsync(Day, new StrainPayload());

        Assert.Equal(SaveOutcome.Deleted, outcome);
        Assert.Empty(_repository.Entries);
    }

    [Fact]
    public async Task Empty_payload_without_entry_stores_nothing()
    {
        var outcome = await CreateService().SaveAsync(Day, new EnergyPayload());

        Assert.Equal(SaveOutcome.Nothing, outcome);
        Assert.Equal(0, _repository.Saves);
    }

    [Fact]
    public async Task Entries_of_other_days_and_modules_are_left_alone()
    {
        var service = CreateService();
        await service.SaveAsync(Day, new EnergyPayload { Overall = 3 });
        await service.SaveAsync(Day.AddDays(-1), new EnergyPayload { Overall = 1 });
        await service.SaveAsync(Day, new SleepPayload { Quality = 5 });

        await service.SaveAsync(Day, new EnergyPayload());

        Assert.Equal(2, _repository.Entries.Count);
        Assert.Null(await service.GetAsync(Day, ModuleId.Energy));
        Assert.NotNull(await service.GetAsync(Day, ModuleId.Sleep));
    }

    [Fact]
    public async Task Modules_with_several_entries_per_day_are_rejected()
    {
        await Assert.ThrowsAsync<ArgumentException>(
            () => CreateService().SaveAsync(Day, new CrashPayload { StartUtc = _clock.UtcNow }));
    }

    [Fact]
    public async Task GetDay_returns_one_entry_per_module()
    {
        var service = CreateService();
        await service.SaveAsync(Day, new EnergyPayload { Overall = 3 });
        await service.SaveAsync(Day, new SleepPayload { Quality = 2 });

        var (entries, skipped) = await service.GetDayAsync(Day);

        Assert.Equal(0, skipped);
        Assert.Equal([ModuleId.Energy, ModuleId.Sleep], entries.Keys.Order());
    }

    [Fact]
    public async Task Cards_asking_for_the_same_day_at_the_same_time_share_one_load()
    {
        var service = CreateService();
        await service.SaveAsync(Day, new EnergyPayload { Overall = 3 });
        var before = _repository.RangeQueries;

        var reads = new[] { ModuleId.Energy, ModuleId.Sleep, ModuleId.Pain, ModuleId.Strain }
            .Select(m => service.GetAsync(Day, m));
        await Task.WhenAll(reads);

        Assert.Equal(1, _repository.RangeQueries - before);
    }

    [Fact]
    public async Task The_day_and_the_day_before_used_in_turn_load_once_each()
    {
        var service = CreateService();
        var yesterday = Day.AddDays(-1);

        for (var i = 0; i < 3; i++)
        {
            await service.GetDayAsync(Day);
            await service.GetAsync(yesterday, ModuleId.Energy);
            await service.GetAsync(yesterday, ModuleId.Sleep);
        }

        Assert.Equal(2, _repository.RangeQueries);
    }

    [Fact]
    public async Task A_save_is_seen_by_the_next_read()
    {
        var service = CreateService();
        Assert.Null(await service.GetAsync(Day, ModuleId.Energy));

        await service.SaveAsync(Day, new EnergyPayload { Overall = 4 });

        var entry = await service.GetAsync(Day, ModuleId.Energy);
        Assert.Equal(4, ((EnergyPayload)entry!.Payload).Overall);
        Assert.Equal(4, ((EnergyPayload)(await service.GetDayAsync(Day)).Entries[ModuleId.Energy].Payload).Overall);
    }

    [Fact]
    public async Task Saving_reads_the_stored_entry_afresh_not_from_the_shared_load()
    {
        var service = CreateService();
        await service.GetDayAsync(Day);
        var before = _repository.RangeQueries;

        // Written behind the service's back, so the shared load still holds the empty day.
        var stored = Entry.Create(Day, new EnergyPayload { Overall = 1 }, _clock);
        _repository.Entries[stored.Id] = stored;

        var outcome = await service.SaveAsync(Day, new EnergyPayload { Overall = 2 });

        Assert.Equal(SaveOutcome.Updated, outcome);
        Assert.Equal(stored.Id, Assert.Single(_repository.Entries.Values).Id);
        Assert.Equal(1, _repository.RangeQueries - before);
    }

    [Fact]
    public async Task A_change_from_elsewhere_loads_the_day_again()
    {
        var service = CreateService();
        await service.GetDayAsync(Day);

        var stored = Entry.Create(Day, new SleepPayload { Quality = 3 }, _clock);
        _repository.Entries[stored.Id] = stored;
        _changes.Notify();

        Assert.NotNull(await service.GetAsync(Day, ModuleId.Sleep));
    }

    [Fact]
    public async Task A_failed_load_is_not_kept()
    {
        var service = CreateService();
        await service.SaveAsync(Day, new EnergyPayload { Overall = 3 });
        _repository.FailRangeWith = new InvalidOperationException();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetDayAsync(Day));

        _repository.FailRangeWith = null;
        Assert.Single((await service.GetDayAsync(Day)).Entries);
    }

    [Fact]
    public async Task The_count_of_unreadable_entries_is_kept_in_the_shared_load()
    {
        var service = CreateService();
        _repository.Unreadable = 2;

        var first = await service.GetDayAsync(Day);
        var second = await service.GetDayAsync(Day);

        Assert.Equal(2, first.SkippedCount);
        Assert.Equal(2, second.SkippedCount);
        Assert.Equal(1, _repository.RangeQueries);
    }

    [Fact]
    public async Task The_shared_entries_of_a_day_cannot_be_changed_by_a_caller()
    {
        var service = CreateService();
        await service.SaveAsync(Day, new EnergyPayload { Overall = 3 });

        var (entries, _) = await service.GetDayAsync(Day);

        Assert.False(entries is IDictionary<ModuleId, Entry> { IsReadOnly: false });
    }

    /// <summary>Two entries of a module on one day, as a replaced backup can bring them: the older one was changed first.</summary>
    private (Entry Older, Entry Newer) StoreTwoOfTheDay()
    {
        var older = Entry.Create(Day, new EnergyPayload { Overall = 2 }, _clock);
        _clock.Advance(TimeSpan.FromMinutes(1));
        var newer = Entry.Create(Day, new EnergyPayload { Overall = 4 }, _clock);
        _clock.Advance(TimeSpan.FromMinutes(1));
        _repository.Entries[older.Id] = older;
        _repository.Entries[newer.Id] = newer;
        return (older, newer);
    }

    [Fact]
    public async Task With_two_entries_of_a_day_the_last_changed_is_shown_and_edited()
    {
        var (older, newer) = StoreTwoOfTheDay();
        var service = CreateService();

        Assert.Equal(newer.Id, (await service.GetAsync(Day, ModuleId.Energy))!.Id);
        Assert.Equal(newer.Id, (await service.GetDayAsync(Day)).Entries[ModuleId.Energy].Id);

        Assert.Equal(SaveOutcome.Updated, await service.SaveAsync(Day, new EnergyPayload { Overall = 5 }));

        Assert.Equal(2, ((EnergyPayload)_repository.Entries[older.Id].Payload).Overall);
        Assert.Equal(5, ((EnergyPayload)_repository.Entries[newer.Id].Payload).Overall);
    }

    [Fact]
    public async Task Emptying_a_card_removes_every_entry_of_the_module_on_that_day()
    {
        StoreTwoOfTheDay();
        var service = CreateService();

        Assert.Equal(SaveOutcome.Deleted, await service.SaveAsync(Day, new EnergyPayload()));

        Assert.Empty(_repository.Entries.Values);
        Assert.Null(await service.GetAsync(Day, ModuleId.Energy));
    }
}
