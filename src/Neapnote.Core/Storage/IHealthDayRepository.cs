using Neapnote.Core.Health;

namespace Neapnote.Core.Storage;

/// <summary>Stored day values of a period. <see cref="SkippedCount"/> counts rows that could not be read.</summary>
public sealed record HealthDayQueryResult(IReadOnlyList<HealthDay> Days, int SkippedCount);

/// <summary>
/// The day values computed from <c>health_samples</c>, one encrypted row per day with values (<c>health_days</c>).
/// Derived data: <see cref="HealthDayStore"/> writes them, a row can always be computed again.
/// </summary>
public interface IHealthDayRepository
{
    /// <summary>The readable stored days in [<paramref name="from"/>, <paramref name="to"/>], ordered by day.</summary>
    Task<HealthDayQueryResult> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>
    /// In one transaction: writes each of <paramref name="days"/> over its stored row (readable or not); an empty day
    /// removes its row. Days not named stay as they are.
    /// </summary>
    Task WriteDaysAsync(IReadOnlyList<HealthDay> days, CancellationToken cancellationToken = default);

    /// <summary>Removes every row. Returns the number of rows removed.</summary>
    Task<int> DeleteAllAsync(CancellationToken cancellationToken = default);
}
