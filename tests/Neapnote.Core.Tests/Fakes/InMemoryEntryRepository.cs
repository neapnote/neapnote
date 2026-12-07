using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Storage;

namespace Neapnote.Core.Tests.Fakes;

/// <param name="changes">Moved on by every save and delete, like the real repository.</param>
public sealed class InMemoryEntryRepository(EntryChanges? changes = null) : IEntryRepository
{
    public Dictionary<Guid, Entry> Entries { get; } = [];

    public int Saves { get; private set; }

    public Exception? FailWith { get; set; }

    public Task SaveAsync(Entry entry, CancellationToken cancellationToken = default)
    {
        if (FailWith is not null)
        {
            throw FailWith;
        }

        Entries[entry.Id] = entry;
        Saves++;
        changes?.Notify();
        return Task.CompletedTask;
    }

    public Task<Entry?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Entries.GetValueOrDefault(id));

    /// <summary>How many times <see cref="GetRangeAsync"/> ran.</summary>
    public int RangeQueries { get; private set; }

    /// <summary>Makes <see cref="GetRangeAsync"/> fail while set.</summary>
    public Exception? FailRangeWith { get; set; }

    public Task<EntryQueryResult> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        RangeQueries++;
        if (FailRangeWith is not null)
        {
            return Task.FromException<EntryQueryResult>(FailRangeWith);
        }

        return Task.FromResult(new EntryQueryResult(
            Entries.Values.Where(e => e.Day >= from && e.Day <= to).OrderBy(e => e.Day).ThenBy(e => e.CreatedUtc).ToList(),
            Skipped((d, _) => d >= from && d <= to)));
    }

    /// <summary>How many times <see cref="GetRangeWithModuleAsync"/> ran.</summary>
    public int RangeWithModuleQueries { get; private set; }

    /// <summary>Unreadable entries reported by every query, the same ids each time.</summary>
    public int Unreadable { get; set; }

    /// <summary>
    /// Unreadable records with the plain-text columns the real store filters by: a query reports only those it covers.
    /// </summary>
    public List<(string Id, DateOnly Day, ModuleId Module)> UnreadableRecords { get; } = [];

    private List<string> Skipped(Func<DateOnly, ModuleId, bool> covers) =>
    [
        .. Enumerable.Range(0, Unreadable).Select(i => $"unreadable-{i}"),
        .. UnreadableRecords.Where(r => covers(r.Day, r.Module)).Select(r => r.Id),
    ];

    public Task<EntryQueryResult> GetRangeWithModuleAsync(DateOnly from, DateOnly to, ModuleId module,
        CancellationToken cancellationToken = default)
    {
        RangeWithModuleQueries++;
        if (FailWith is not null)
        {
            throw FailWith;
        }

        return Task.FromResult(new EntryQueryResult(
            Entries.Values.Where(e => (e.Day >= from && e.Day <= to) || e.Module == module)
                .OrderBy(e => e.Day).ThenBy(e => e.CreatedUtc).ToList(), Skipped((d, m) => (d >= from && d <= to) || m == module)));
    }

    /// <summary>How many times <see cref="GetRangeOfModulesAsync"/> ran.</summary>
    public int RangeOfModulesQueries { get; private set; }

    /// <summary>The modules the last <see cref="GetRangeOfModulesAsync"/> asked for, and its "always" module.</summary>
    public (IReadOnlySet<ModuleId> Modules, ModuleId Always, DateOnly From, DateOnly To)? LastRangeOfModules { get; private set; }

    public Task<EntryQueryResult> GetRangeOfModulesAsync(DateOnly from, DateOnly to,
        IReadOnlyCollection<ModuleId> modules, ModuleId always, CancellationToken cancellationToken = default)
    {
        RangeOfModulesQueries++;
        LastRangeOfModules = (modules.ToHashSet(), always, from, to);
        if (FailWith is not null)
        {
            throw FailWith;
        }

        return Task.FromResult(new EntryQueryResult(
            Entries.Values.Where(e => (e.Day >= from && e.Day <= to && modules.Contains(e.Module)) || e.Module == always)
                .OrderBy(e => e.Day).ThenBy(e => e.CreatedUtc).ToList(),
            Skipped((d, m) => (d >= from && d <= to && modules.Contains(m)) || m == always)));
    }

    /// <summary>How many times <see cref="GetModuleAsync"/> ran.</summary>
    public int ModuleQueries { get; private set; }

    /// <summary>Makes <see cref="GetModuleAsync"/> fail while set.</summary>
    public Exception? FailModuleWith { get; set; }

    public Task<EntryQueryResult> GetModuleAsync(ModuleId module, DateOnly? from = null, DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        ModuleQueries++;
        if (FailModuleWith is not null)
        {
            return Task.FromException<EntryQueryResult>(FailModuleWith);
        }

        return Task.FromResult(new EntryQueryResult(
            Entries.Values
                .Where(e => e.Module == module && (from is null || e.Day >= from) && (to is null || e.Day <= to))
                .OrderBy(e => e.Day).ThenBy(e => e.CreatedUtc).ToList(), Skipped((d, m) => m == module && (from is null || d >= from) && (to is null || d <= to))));
    }

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var removed = Entries.Remove(id);
        changes?.Notify();
        return Task.FromResult(removed);
    }
}
