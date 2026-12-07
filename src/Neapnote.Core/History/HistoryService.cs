using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Core.Storage;

namespace Neapnote.Core.History;

/// <summary>
/// Loads the entries of a period for the history in one query: the period plus every crash,
/// because a crash lies under the day of its beginning and one that began earlier still reaches into the period.
/// Core does not log; the caller handles failures and logs only their type.
/// </summary>
public sealed class HistoryService(IEntryRepository repository, IClock clock, EntryChanges changes)
{
    private readonly SharedLoad<DateOnly, HistoryWindow> _recent = new(changes);

    /// <summary>The longest range of the range choice, loaded once when the page opens.</summary>
    public const int MaxRangeDays = 90;

    public async Task<HistoryWindow> LoadAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var result = await repository.GetRangeWithModuleAsync(from, to, ModuleId.Crash, cancellationToken);
        return new HistoryWindow(
            from,
            to,
            [.. result.Entries.Where(e => e.Day >= from && e.Day <= to)],
            [.. result.Entries.Where(e => e.Module == ModuleId.Crash)],
            result.SkippedCount);
    }

    /// <summary>
    /// The last <see cref="MaxRangeDays"/> days up to today. Kept until an entry changes or the day does, so opening
    /// the history again reads nothing.
    /// </summary>
    public Task<HistoryWindow> LoadRecentAsync(CancellationToken cancellationToken = default)
    {
        var today = clock.Today();
        return _recent.GetAsync(today, ct => LoadAsync(today.AddDays(1 - MaxRangeDays), today, ct), cancellationToken);
    }
}
