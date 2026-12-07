using Neapnote.Core.Platform;
using Neapnote.Core.Storage;

namespace Neapnote.Core.Health;

/// <summary>
/// Keeps the stored day values (<c>health_days</c>) in step with the stored samples. Reading 90 days
/// of raw samples means tens of thousands of decryptions (heart rate alone about 700 a day), several seconds on a
/// phone; the day values are one row per day. After a sync only the changed days are computed again; when the version
/// of the computation or the source of a kind changes (source choice, or "automatic" picking another source), every
/// day is. All work on the stored days runs one at a time, so a later sample change always wins. Core does not log.
/// </summary>
public sealed class HealthDayStore(
    IHealthSampleRepository samples,
    IHealthDayRepository days,
    HealthSettingsStore settings,
    IClock clock)
{
    /// <summary>Raise when <see cref="HealthDayAggregator"/> computes differently: every day is computed again.</summary>
    public const int ComputationVersion = 1;

    /// <summary>Days read and written in one step of a rebuild; bounds the memory of one step.</summary>
    internal const int ChunkDays = 14;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile bool _rebuilding;

    /// <summary>Whether every day is being computed again (after an update or a source change); may take seconds.</summary>
    public bool IsRebuilding => _rebuilding;

    /// <summary>Raised when <see cref="IsRebuilding"/> changes; not on the UI thread.</summary>
    public event Action? RebuildingChanged;

    /// <summary>
    /// The stored day values of the period, ordered by day; days without values are missing. While Health Connect is
    /// switched off (<see cref="HealthSettings.Enabled"/>) the result is empty: kept values stay hidden everywhere.
    /// </summary>
    public async Task<HealthDayQueryResult> GetRangeAsync(DateOnly from, DateOnly to,
        CancellationToken cancellationToken = default) =>
        await settings.IsEnabledAsync(cancellationToken)
            ? await days.GetRangeAsync(from, to, cancellationToken)
            : new HealthDayQueryResult([], 0);

    /// <summary>
    /// Computes every day again when the stored values were computed on another basis (first start after the update,
    /// another source, an earlier failure). Returns whether it did.
    /// </summary>
    public async Task<bool> EnsureCurrentAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var basis = await CurrentBasisAsync(cancellationToken);
            if (basis.Equals(await settings.LoadDayBasisAsync(cancellationToken)))
            {
                return false;
            }

            await RebuildAsync(basis, [], cancellationToken);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Computes the fields of <paramref name="changed"/> again after their samples changed (a training also feeds the
    /// next day); every covered field when the basis changed with them (a new source can become the "automatic" one).
    /// Other fields of those days stay as stored.
    /// </summary>
    public async Task RefreshAsync(IReadOnlyCollection<(DateOnly Day, HealthDataKind Kind)> changed,
        CancellationToken cancellationToken = default)
    {
        if (changed.Count == 0)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var fields = changed.SelectMany(c => HealthDayFields.Reach(c.Day, c.Kind)).ToList();
            var basis = await CurrentBasisAsync(cancellationToken);
            if (!basis.Equals(await settings.LoadDayBasisAsync(cancellationToken)))
            {
                // The changed fields too: one whose last raw value was just removed is no longer covered, but its
                // stored value is stale (removing a source's last value is what changes the basis then).
                await RebuildAsync(basis, fields, cancellationToken);
                return;
            }

            try
            {
                await ComputeAsync(ByDay(fields), basis.Origins, cancellationToken);
            }
            catch
            {
                // Some days may be stale now: the next check computes all of them again.
                await settings.ResetDayBasisAsync(CancellationToken.None);
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Removes every stored day value (after "Delete read values"); the samples are gone already.</summary>
    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await days.DeleteAllAsync(cancellationToken);
            await settings.ResetDayBasisAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<HealthDayBasis> CurrentBasisAsync(CancellationToken cancellationToken)
    {
        var chosen = (await settings.LoadAsync(cancellationToken)).PreferredOrigins;
        var originDays = await samples.GetAllOriginDaysAsync(cancellationToken);
        return new HealthDayBasis(ComputationVersion, HealthSources.Resolve(chosen, originDays));
    }

    /// <param name="alsoFields">Fields to compute besides the covered ones (just changed, maybe no longer covered).</param>
    private async Task RebuildAsync(HealthDayBasis basis, IReadOnlyList<(DateOnly Day, HealthDataKind Kind)> alsoFields,
        CancellationToken cancellationToken)
    {
        SetRebuilding(true);
        try
        {
            // The basis goes first: should the rebuild stop half way, the next check starts it again.
            await settings.ResetDayBasisAsync(cancellationToken);
            // Only fields with raw values are computed. Fields without (days from a backup whose raw values were not
            // kept) are frozen: never computed, never cleared, whatever the version or source.
            var covered = await samples.GetCoverageAsync(DateOnly.MinValue, DateOnly.MaxValue, cancellationToken);
            await ComputeAsync(ByDay(covered.SelectMany(c => HealthDayFields.Reach(c.Day, c.Kind)).Concat(alsoFields)),
                basis.Origins, cancellationToken);
            await settings.SaveDayBasisAsync(basis, cancellationToken);
        }
        finally
        {
            SetRebuilding(false);
        }
    }

    private static SortedDictionary<DateOnly, HashSet<HealthDataKind>> ByDay(
        IEnumerable<(DateOnly Day, HealthDataKind Kind)> pairs)
    {
        var byDay = new SortedDictionary<DateOnly, HashSet<HealthDataKind>>();
        foreach (var (day, kind) in pairs)
        {
            if (!byDay.TryGetValue(day, out var kinds))
            {
                byDay[day] = kinds = [];
            }

            kinds.Add(kind);
        }

        return byDay;
    }

    /// <summary>
    /// Computes the named fields of each day, in runs of at most <see cref="ChunkDays"/> days (bounds the memory of
    /// one step; old values stay readable meanwhile). The other fields keep their stored values; a day left empty
    /// loses its row.
    /// </summary>
    private async Task ComputeAsync(SortedDictionary<DateOnly, HashSet<HealthDataKind>> fields,
        IReadOnlyDictionary<HealthDataKind, string> origins, CancellationToken cancellationToken)
    {
        foreach (var (from, to) in Runs(fields.Keys))
        {
            var stored = (await days.GetRangeAsync(from, to, cancellationToken)).Days.ToDictionary(d => d.Day);
            // The day before as well: a training session can reach over midnight.
            var read = await samples.GetRangeAsync(from.AddDays(-1), to, null, cancellationToken);
            var computed = HealthDayAggregator.Aggregate(read.Samples, from, to, origins, clock.LocalTimeZone)
                .ToDictionary(d => d.Day);
            var write = new List<HealthDay>();
            for (var day = from; day <= to; day = day.AddDays(1))
            {
                var fresh = computed.GetValueOrDefault(day) ?? new HealthDay(day);
                // An unreadable row counts as empty and is replaced by what can be computed.
                var result = stored.GetValueOrDefault(day) ?? new HealthDay(day);
                foreach (var kind in fields[day])
                {
                    result = result.WithFieldOf(fresh, kind);
                }

                write.Add(result);
            }

            await days.WriteDaysAsync(write, cancellationToken);
        }
    }

    /// <summary>Consecutive days as ranges of at most <see cref="ChunkDays"/> days.</summary>
    internal static IEnumerable<(DateOnly From, DateOnly To)> Runs(IEnumerable<DateOnly> changed)
    {
        DateOnly? start = null;
        var end = default(DateOnly);
        foreach (var day in changed.Distinct().Order())
        {
            if (start is { } s && day == end.AddDays(1) && day.DayNumber - s.DayNumber < ChunkDays)
            {
                end = day;
                continue;
            }

            if (start is { } open)
            {
                yield return (open, end);
            }

            start = day;
            end = day;
        }

        if (start is { } last)
        {
            yield return (last, end);
        }
    }

    private void SetRebuilding(bool value)
    {
        _rebuilding = value;
        RebuildingChanged?.Invoke();
    }
}
