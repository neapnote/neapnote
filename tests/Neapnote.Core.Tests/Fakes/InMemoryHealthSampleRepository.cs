using Neapnote.Core.Health;
using Neapnote.Core.Storage;

namespace Neapnote.Core.Tests.Fakes;

/// <summary>Same semantics as the SQLite repository, without encryption.</summary>
public sealed class InMemoryHealthSampleRepository : IHealthSampleRepository
{
    public List<HealthSample> Samples { get; } = [];

    /// <summary>Makes <see cref="ApplyAsync"/> fail while set.</summary>
    public Exception? FailApplyWith { get; set; }

    public int ApplyCalls { get; private set; }

    /// <summary>The kinds asked for by each <see cref="GetRangeAsync"/> (null: all).</summary>
    public List<IReadOnlyCollection<HealthDataKind>?> RangeQueries { get; } = [];

    public Task<HealthSampleQueryResult> GetRangeAsync(DateOnly from, DateOnly to,
        IReadOnlyCollection<HealthDataKind>? kinds = null, CancellationToken cancellationToken = default)
    {
        RangeQueries.Add(kinds);
        return Task.FromResult(new HealthSampleQueryResult(
            Samples.Where(s => s.Day >= from && s.Day <= to && (kinds is null || kinds.Contains(s.Kind))).OrderBy(s => s.StartUtc).ToList(), 0));
    }

    public Task<HealthSampleQueryResult> GetAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new HealthSampleQueryResult(Samples.OrderBy(s => s.StartUtc).ToList(), 0));

    public Task<HealthApplyResult> ApplyAsync(HealthDataKind kind, IReadOnlyList<HealthSample> upserts,
        IReadOnlyCollection<string> deletedIds, DateTimeOffset? replaceFromUtc,
        CancellationToken cancellationToken = default)
    {
        if (FailApplyWith is not null)
        {
            return Task.FromException<HealthApplyResult>(FailApplyWith);
        }

        ApplyCalls++;
        var deleted = 0;
        var days = new HashSet<DateOnly>();
        int Remove(Predicate<HealthSample> match)
        {
            foreach (var removed in Samples.Where(s => match(s)))
            {
                days.Add(removed.Day);
            }

            return Samples.RemoveAll(match);
        }

        if (replaceFromUtc is { } from)
        {
            deleted += Remove(s => s.Kind == kind && s.StartUtc >= from);
        }

        deleted += Remove(s => s.Kind == kind && deletedIds.Contains(s.Id));
        var valid = upserts.Where(s => s.Kind == kind && HealthSampleRules.Violations(s).Count == 0).ToList();
        foreach (var sample in valid)
        {
            Remove(s => s.Id == sample.Id);
            deleted += Remove(s =>
                s.Kind == sample.Kind && s.Origin == sample.Origin && s.StartUtc == sample.StartUtc);
            Samples.Add(sample);
            days.Add(sample.Day);
        }

        return Task.FromResult(new HealthApplyResult(valid.Count, deleted, upserts.Count - valid.Count, days));
    }

    public Task<IReadOnlyDictionary<string, int>> GetOriginDaysAsync(HealthDataKind kind,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, int>>(Samples.Where(s => s.Kind == kind)
            .GroupBy(s => s.Origin).ToDictionary(g => g.Key, g => g.Select(s => s.Day).Distinct().Count()));

    public Task<IReadOnlyDictionary<HealthDataKind, IReadOnlyDictionary<string, int>>> GetAllOriginDaysAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<HealthDataKind, IReadOnlyDictionary<string, int>>>(Samples
            .GroupBy(s => s.Kind)
            .ToDictionary(k => k.Key, k => (IReadOnlyDictionary<string, int>)k.GroupBy(s => s.Origin)
                .ToDictionary(g => g.Key, g => g.Select(s => s.Day).Distinct().Count())));

    public Task<IReadOnlyList<(DateOnly Day, HealthDataKind Kind)>> GetCoverageAsync(DateOnly from, DateOnly to,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<(DateOnly, HealthDataKind)>>(
            [.. Samples.Where(s => s.Day >= from && s.Day <= to).Select(s => (s.Day, s.Kind)).Distinct()]);

    public Task<int> DeleteAllAsync(CancellationToken cancellationToken = default)
    {
        var count = Samples.Count;
        Samples.Clear();
        return Task.FromResult(count);
    }
}
