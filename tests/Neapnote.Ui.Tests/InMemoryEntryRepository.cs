using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Storage;

namespace Neapnote.Ui.Tests;

/// <param name="changes">Moved on by every save and delete, like the real repository.</param>
internal sealed class InMemoryEntryRepository(EntryChanges? changes = null) : IEntryRepository
{
    public Dictionary<Guid, Entry> Entries { get; } = [];

    /// <summary>Makes every module read, save and delete fail, like a locked database.</summary>
    public Exception? FailWith { get; set; }

    /// <summary>The next save waits for this.</summary>
    public TaskCompletionSource? SaveGate { get; set; }

    /// <summary>The next module read takes its snapshot now and returns it when this completes.</summary>
    public TaskCompletionSource? ReadGate { get; set; }

    /// <summary>How many times <see cref="GetRangeWithModuleAsync"/> ran.</summary>
    public int RangeWithModuleQueries { get; private set; }

    /// <summary>Unreadable entries every <see cref="GetRangeWithModuleAsync"/> reports.</summary>
    public int Unreadable { get; set; }

    /// <summary>The same ids in every read: they stand for the same stored records.</summary>
    private List<string> UnreadableIds => [.. Enumerable.Range(0, Unreadable).Select(i => $"unreadable-{i}")];

    public async Task SaveAsync(Entry entry, CancellationToken cancellationToken = default)
    {
        if (SaveGate is { } gate)
        {
            SaveGate = null;
            await gate.Task;
        }

        ThrowIfFailing();
        Entries[entry.Id] = entry;
        changes?.Notify();
    }

    /// <summary>For fakes that change <see cref="Entries"/> like a write path of the real app (restore, merge).</summary>
    public void NotifyChanged() => changes?.Notify();

    public Task<Entry?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Entries.GetValueOrDefault(id));

    /// <summary>The days each <see cref="GetRangeAsync"/> asked for, in order.</summary>
    public List<(DateOnly From, DateOnly To)> RangeQueries { get; } = [];

    public Task<EntryQueryResult> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        lock (RangeQueries)
        {
            RangeQueries.Add((from, to));
        }

        return Task.FromResult(new EntryQueryResult(
            Entries.Values.Where(e => e.Day >= from && e.Day <= to).OrderBy(e => e.Day).ThenBy(e => e.CreatedUtc).ToList()));
    }

    public Task<EntryQueryResult> GetRangeWithModuleAsync(DateOnly from, DateOnly to, ModuleId module,
        CancellationToken cancellationToken = default)
    {
        RangeWithModuleQueries++;
        ThrowIfFailing();
        return Task.FromResult(new EntryQueryResult(
            Entries.Values.Where(e => (e.Day >= from && e.Day <= to) || e.Module == module)
                .OrderBy(e => e.Day).ThenBy(e => e.CreatedUtc).ToList(), UnreadableIds));
    }

    /// <summary>The next analysis read waits for this.</summary>
    public TaskCompletionSource? AnalysisGate { get; set; }

    public async Task<EntryQueryResult> GetRangeOfModulesAsync(DateOnly from, DateOnly to,
        IReadOnlyCollection<ModuleId> modules, ModuleId always, CancellationToken cancellationToken = default)
    {
        if (AnalysisGate is { } gate)
        {
            AnalysisGate = null;
            await gate.Task;
        }

        ThrowIfFailing();
        return new EntryQueryResult(
            Entries.Values.Where(e => (e.Day >= from && e.Day <= to && modules.Contains(e.Module)) || e.Module == always)
                .OrderBy(e => e.Day).ThenBy(e => e.CreatedUtc).ToList(),
            UnreadableIds);
    }

    public async Task<EntryQueryResult> GetModuleAsync(ModuleId module, DateOnly? from = null, DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfFailing();
        var result = new EntryQueryResult(
            Entries.Values
                .Where(e => e.Module == module && (from is null || e.Day >= from) && (to is null || e.Day <= to))
                .OrderBy(e => e.Day).ThenBy(e => e.CreatedUtc).ToList());
        if (ReadGate is { } gate)
        {
            ReadGate = null;
            await gate.Task;
        }

        return result;
    }

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        ThrowIfFailing();
        var removed = Entries.Remove(id);
        changes?.Notify();
        return Task.FromResult(removed);
    }

    private void ThrowIfFailing()
    {
        if (FailWith is not null)
        {
            throw FailWith;
        }
    }
}
