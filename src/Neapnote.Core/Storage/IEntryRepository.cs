using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Storage;

/// <summary>
/// Entries of a period. <see cref="SkippedIds"/> names the stored entries that could not be read, by their id as stored
/// (a plain-text column; kept as text, so that two damaged ids stay two), so that a caller combining two queries
/// counts each of them once.
/// </summary>
public sealed record EntryQueryResult(IReadOnlyList<Entry> Entries, IReadOnlyList<string> SkippedIds)
{
    public EntryQueryResult(IReadOnlyList<Entry> entries)
        : this(entries, [])
    {
    }

    public int SkippedCount => SkippedIds.Count;
}

public interface IEntryRepository
{
    /// <summary>Inserts the entry or replaces the stored entry with the same ID.</summary>
    /// <exception cref="ArgumentException">The payload has invalid fields.</exception>
    Task SaveAsync(Entry entry, CancellationToken cancellationToken = default);

    /// <exception cref="RecordUnreadableException">The stored entry cannot be decrypted or read.</exception>
    Task<Entry?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// All readable entries from <paramref name="from"/> to <paramref name="to"/> (inclusive), ordered by day and
    /// creation time. Unreadable entries are skipped and counted, never deleted.
    /// </summary>
    Task<EntryQueryResult> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>
    /// All readable entries from <paramref name="from"/> to <paramref name="to"/> (inclusive) plus all readable entries of
    /// <paramref name="module"/> on any day, in one query: each stored record is read once, so an unreadable one is
    /// counted once. The history uses it for crashes that began before the period. An unreadable entry of any day
    /// cannot be told apart from one of the module (its day and module are not readable), so it counts as skipped in
    /// every period.
    /// </summary>
    Task<EntryQueryResult> GetRangeWithModuleAsync(DateOnly from, DateOnly to, ModuleId module,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The readable entries of <paramref name="modules"/> from <paramref name="from"/> to <paramref name="to"/>
    /// (inclusive) plus all readable entries of <paramref name="always"/> on any day, in one query, ordered by day and
    /// creation time. Records of other modules are not read, so an unreadable one of them is not counted. An empty
    /// <paramref name="modules"/> gives only the entries of <paramref name="always"/>.
    /// </summary>
    Task<EntryQueryResult> GetRangeOfModulesAsync(DateOnly from, DateOnly to, IReadOnlyCollection<ModuleId> modules,
        ModuleId always, CancellationToken cancellationToken = default);

    /// <summary>
    /// The readable entries of one module, optionally limited to days from <paramref name="from"/> and/or up to
    /// <paramref name="to"/> (inclusive), ordered by day and creation time. Unreadable entries are skipped and counted.
    /// </summary>
    Task<EntryQueryResult> GetModuleAsync(ModuleId module, DateOnly? from = null, DateOnly? to = null,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
