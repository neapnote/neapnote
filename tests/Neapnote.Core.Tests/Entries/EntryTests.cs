using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.Entries;

public class EntryTests
{
    private static readonly DateOnly Day = new(2026, 10, 1);

    private readonly FakeClock clock = new(new DateTimeOffset(2026, 10, 1, 18, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Create_sets_id_day_and_timestamps()
    {
        var entry = Entry.Create(Day, new EnergyPayload { Overall = 3 }, clock);

        Assert.NotEqual(Guid.Empty, entry.Id);
        Assert.Equal(7, entry.Id.Version);
        Assert.Equal(Day, entry.Day);
        Assert.Equal(ModuleId.Energy, entry.Module);
        Assert.Equal(clock.UtcNow, entry.CreatedUtc);
        Assert.Equal(clock.UtcNow, entry.UpdatedUtc);
        Assert.Equal(TimeSpan.Zero, entry.CreatedUtc.Offset);
    }

    [Fact]
    public void Ids_are_unique_and_ordered_by_creation_time()
    {
        var first = Entry.Create(Day, new NotePayload(), clock);
        clock.Advance(TimeSpan.FromSeconds(1));
        var second = Entry.Create(Day, new NotePayload(), clock);

        Assert.True(first.Id.CompareTo(second.Id) < 0);
    }

    [Fact]
    public void WithPayload_keeps_identity_and_updates_timestamp()
    {
        var entry = Entry.Create(Day, new EnergyPayload { Overall = 3 }, clock);
        clock.Advance(TimeSpan.FromMinutes(5));

        var updated = entry.WithPayload(new EnergyPayload { Overall = 4 }, clock);

        Assert.Equal(entry.Id, updated.Id);
        Assert.Equal(entry.Day, updated.Day);
        Assert.Equal(entry.CreatedUtc, updated.CreatedUtc);
        Assert.Equal(clock.UtcNow, updated.UpdatedUtc);
        Assert.Equal(new EnergyPayload { Overall = 4 }, updated.Payload);
    }

    [Fact]
    public void WithPayload_rejects_a_different_module()
    {
        var entry = Entry.Create(Day, new EnergyPayload(), clock);

        Assert.Throws<ArgumentException>(() => entry.WithPayload(new SleepPayload(), clock));
    }

    [Fact]
    public void The_latest_entry_is_the_last_changed_and_equal_times_go_by_id()
    {
        var first = Entry.Create(Day, new EnergyPayload { Overall = 1 }, clock);
        var second = Entry.Create(Day, new EnergyPayload { Overall = 2 }, clock);
        clock.Advance(TimeSpan.FromMinutes(1));
        var changed = first.WithPayload(new EnergyPayload { Overall = 3 }, clock);
        var (smaller, larger) = first.Id.CompareTo(second.Id) < 0 ? (first, second) : (second, first);

        Assert.Same(changed, new[] { second, changed }.Latest());
        Assert.Same(smaller, new[] { larger, smaller }.Latest());
        Assert.Same(smaller, new[] { smaller, larger }.Latest());
    }
}
