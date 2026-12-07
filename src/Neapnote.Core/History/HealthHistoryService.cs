using Neapnote.Core.Health;
using Neapnote.Core.Platform;
using Neapnote.Core.Storage;

namespace Neapnote.Core.History;

/// <summary>
/// The stored Health Connect day values of the last <see cref="HistoryService.MaxRangeDays"/> days for the history
/// charts: one read of <c>health_days</c> (90 rows, never the raw samples), kept until the
/// health values or the day change. Core does not log; the caller handles failures and logs only their type.
/// </summary>
public sealed class HealthHistoryService(HealthDayStore store, IClock clock, HealthValueChanges changes)
{
    private readonly SharedLoad<DateOnly, IReadOnlyDictionary<DateOnly, HealthDay>> _recent = new(changes);

    public Task<IReadOnlyDictionary<DateOnly, HealthDay>> LoadRecentAsync(CancellationToken cancellationToken = default)
    {
        var today = clock.Today();
        return _recent.GetAsync(today, ct => LoadAsync(today.AddDays(1 - HistoryService.MaxRangeDays), today, ct),
            cancellationToken);
    }

    private async Task<IReadOnlyDictionary<DateOnly, HealthDay>> LoadAsync(DateOnly from, DateOnly to,
        CancellationToken cancellationToken) =>
        (await store.GetRangeAsync(from, to, cancellationToken)).Days.ToDictionary(d => d.Day);
}
