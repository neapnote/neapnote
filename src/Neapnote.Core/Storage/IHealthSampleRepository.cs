using Neapnote.Core.Health;

namespace Neapnote.Core.Storage;

/// <summary>Samples of a period. <see cref="SkippedCount"/> counts stored samples that could not be read.</summary>
public sealed record HealthSampleQueryResult(IReadOnlyList<HealthSample> Samples, int SkippedCount);

/// <param name="Written">Samples inserted or replaced.</param>
/// <param name="Deleted">Stored rows removed (by ID, by the replaced window, or because a written sample took their place).</param>
/// <param name="Rejected">Samples left out because they broke <see cref="HealthSampleRules"/> or had another kind.</param>
/// <param name="ChangedDays">The days of the written and of the removed rows; their day values are computed again.</param>
public sealed record HealthApplyResult(int Written, int Deleted, int Rejected,
    IReadOnlyCollection<DateOnly>? ChangedDays = null);

/// <summary>
/// Stores Health Connect records encrypted in <c>health_samples</c>.
/// </summary>
public interface IHealthSampleRepository
{
    /// <summary>
    /// Readable samples whose day lies in [<paramref name="from"/>, <paramref name="to"/>], ordered by start; only of
    /// <paramref name="kinds"/> when given (others are not decrypted).
    /// </summary>
    Task<HealthSampleQueryResult> GetRangeAsync(DateOnly from, DateOnly to,
        IReadOnlyCollection<HealthDataKind>? kinds = null, CancellationToken cancellationToken = default);

    /// <summary>All readable samples, ordered by start (for the backup).</summary>
    Task<HealthSampleQueryResult> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// In one transaction: removes the rows of <paramref name="kind"/> starting at or after
    /// <paramref name="replaceFromUtc"/> (when set), removes <paramref name="deletedIds"/>, then writes
    /// <paramref name="upserts"/> (a sample replaces a stored one with the same ID or the same kind, origin and start).
    /// Invalid samples are left out and counted, never stored.
    /// </summary>
    Task<HealthApplyResult> ApplyAsync(HealthDataKind kind, IReadOnlyList<HealthSample> upserts,
        IReadOnlyCollection<string> deletedIds, DateTimeOffset? replaceFromUtc,
        CancellationToken cancellationToken = default);

    /// <summary>For each origin of <paramref name="kind"/>, the number of days with data (from the plain columns).</summary>
    Task<IReadOnlyDictionary<string, int>> GetOriginDaysAsync(HealthDataKind kind,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// For every kind with data, the number of days with data per origin, in one read of the plain columns (the
    /// "automatic" source choice, <see cref="HealthSources.Resolve"/>).
    /// </summary>
    Task<IReadOnlyDictionary<HealthDataKind, IReadOnlyDictionary<string, int>>> GetAllOriginDaysAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Every (day, kind) with at least one stored sample in [<paramref name="from"/>, <paramref name="to"/>], read from
    /// the plain columns (unreadable rows count too). Day values of other (day, kind) pairs are frozen.
    /// </summary>
    Task<IReadOnlyList<(DateOnly Day, HealthDataKind Kind)>> GetCoverageAsync(DateOnly from, DateOnly to,
        CancellationToken cancellationToken = default);

    /// <summary>Removes every sample, readable or not. Returns the number of rows removed.</summary>
    Task<int> DeleteAllAsync(CancellationToken cancellationToken = default);
}
