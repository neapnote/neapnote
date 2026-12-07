using System.Collections.Frozen;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Core.Storage;

namespace Neapnote.Core.CheckIn;

public enum SaveOutcome
{
    /// <summary>The payload was empty and nothing was stored.</summary>
    Nothing,
    Created,
    Updated,
    Deleted,
}

/// <summary>
/// Reads and writes the single entry of a module on a day (<see cref="Cardinality.OnePerDay"/>). An empty payload
/// removes the entry instead of storing a record without values.
/// Reads share one load per day: the cards of "Today" all ask for the day before ("as yesterday"), the page for the day
/// itself. The last two days are kept until an entry changes; saving always reads the stored entry afresh.
/// </summary>
public sealed class ModuleEntryService(IEntryRepository repository, IClock clock, EntryChanges changes)
{
    // Two slots, so that the day and the day before do not push each other out.
    private readonly SharedLoad<DateOnly, DayEntries> _days = new(2, changes);

    public async Task<Entry?> GetAsync(DateOnly day, ModuleId module, CancellationToken cancellationToken = default)
    {
        EnsureOnePerDay(module);
        return (await LoadDayAsync(day, cancellationToken)).Entries.GetValueOrDefault(module);
    }

    /// <summary>All modules' entries of a day, keyed by module. Unreadable entries are counted, not returned.</summary>
    public async Task<(IReadOnlyDictionary<ModuleId, Entry> Entries, int SkippedCount)> GetDayAsync(
        DateOnly day, CancellationToken cancellationToken = default)
    {
        var loaded = await LoadDayAsync(day, cancellationToken);
        return (loaded.Entries, loaded.SkippedCount);
    }

    public async Task<SaveOutcome> SaveAsync(
        DateOnly day, ModulePayload payload, CancellationToken cancellationToken = default)
    {
        // Read afresh, never from the shared load: the decision below must see what is stored right now.
        EnsureOnePerDay(payload.Module);
        var stored = (await repository.GetRangeAsync(day, day, cancellationToken)).Entries
            .Where(e => e.Module == payload.Module)
            .NewestFirst()
            .ToList();
        var existing = stored.FirstOrDefault();
        if (payload.IsEmpty())
        {
            if (existing is null)
            {
                return SaveOutcome.Nothing;
            }

            // All of the day: an older duplicate would otherwise show up again once the shown one is gone.
            foreach (var entry in stored)
            {
                await repository.DeleteAsync(entry.Id, cancellationToken);
            }

            return SaveOutcome.Deleted;
        }

        if (existing is null)
        {
            await repository.SaveAsync(Entry.Create(day, payload, clock), cancellationToken);
            return SaveOutcome.Created;
        }

        await repository.SaveAsync(existing.WithPayload(payload, clock), cancellationToken);
        return SaveOutcome.Updated;
    }

    private Task<DayEntries> LoadDayAsync(DateOnly day, CancellationToken cancellationToken) =>
        _days.GetAsync(day, async ct =>
        {
            var result = await repository.GetRangeAsync(day, day, ct);
            var entries = result.Entries
                .Where(e => ModuleCatalog.Get(e.Module).Cardinality == Cardinality.OnePerDay)
                .GroupBy(e => e.Module)
                .ToFrozenDictionary(g => g.Key, g => g.Latest());
            return new DayEntries(entries, result.SkippedCount);
        }, cancellationToken);

    /// <summary>
    /// Shared between callers, so nothing in it can change: a frozen dictionary of entries, which are records with
    /// init-only values (checked by a test).
    /// </summary>
    private sealed record DayEntries(FrozenDictionary<ModuleId, Entry> Entries, int SkippedCount);

    private static void EnsureOnePerDay(ModuleId module)
    {
        if (ModuleCatalog.Get(module).Cardinality != Cardinality.OnePerDay)
        {
            throw new ArgumentException("The module can have several entries per day.", nameof(module));
        }
    }
}
