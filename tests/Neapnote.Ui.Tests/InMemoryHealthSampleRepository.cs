using Neapnote.Core.Health;
using Neapnote.Core.Storage;

namespace Neapnote.Ui.Tests;

/// <summary>Same semantics as the SQLite repository, without encryption.</summary>
/// <param name="changes">Moved on by every apply and delete, like the real repository.</param>
internal sealed class InMemoryHealthSampleRepository(HealthValueChanges? changes = null) : IHealthSampleRepository
{
    public List<HealthSample> Samples { get; } = [];

    public int ApplyCalls { get; private set; }

    /// <summary>Runs at the start of every <see cref="ApplyAsync"/>.</summary>
    public Action? OnApply { get; set; }

    public Task<HealthSampleQueryResult> GetRangeAsync(DateOnly from, DateOnly to,
        IReadOnlyCollection<HealthDataKind>? kinds = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(new HealthSampleQueryResult(
            Samples.Where(s => s.Day >= from && s.Day <= to && (kinds is null || kinds.Contains(s.Kind))).OrderBy(s => s.StartUtc).ToList(), 0));

    public Task<HealthSampleQueryResult> GetAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new HealthSampleQueryResult(Samples.OrderBy(s => s.StartUtc).ToList(), 0));

    public Task<HealthApplyResult> ApplyAsync(HealthDataKind kind, IReadOnlyList<HealthSample> upserts,
        IReadOnlyCollection<string> deletedIds, DateTimeOffset? replaceFromUtc,
        CancellationToken cancellationToken = default)
    {
        ApplyCalls++;
        OnApply?.Invoke();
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

        if (valid.Count > 0 || deleted > 0)
        {
            changes?.Notify();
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

    /// <summary>Runs first in <see cref="DeleteAllAsync"/>: looks at the state while deleting, or throws.</summary>
    public Func<Task>? OnDeleteAll { get; set; }

    public async Task<int> DeleteAllAsync(CancellationToken cancellationToken = default)
    {
        if (OnDeleteAll is { } hook)
        {
            await hook();
        }

        var count = Samples.Count;
        Samples.Clear();
        if (count > 0)
        {
            changes?.Notify();
        }

        return count;
    }
}
