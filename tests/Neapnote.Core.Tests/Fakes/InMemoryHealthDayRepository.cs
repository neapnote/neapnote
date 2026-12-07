using Neapnote.Core.Health;
using Neapnote.Core.Storage;

namespace Neapnote.Core.Tests.Fakes;

/// <summary>Same semantics as the SQLite repository, without encryption.</summary>
/// <param name="changes">Moved on by every write, like the real repository.</param>
public sealed class InMemoryHealthDayRepository(HealthValueChanges? changes = null) : IHealthDayRepository
{
    public SortedDictionary<DateOnly, HealthDay> Days { get; } = [];

    public int RangeReads { get; private set; }

    public Task<HealthDayQueryResult> GetRangeAsync(DateOnly from, DateOnly to,
        CancellationToken cancellationToken = default)
    {
        RangeReads++;
        return Task.FromResult(new HealthDayQueryResult(
            Days.Where(p => p.Key >= from && p.Key <= to).Select(p => p.Value).ToList(), 0));
    }

    public Task WriteDaysAsync(IReadOnlyList<HealthDay> days, CancellationToken cancellationToken = default)
    {
        foreach (var day in days)
        {
            if (day.IsEmpty)
            {
                Days.Remove(day.Day);
            }
            else
            {
                Days[day.Day] = day;
            }
        }

        changes?.Notify();
        return Task.CompletedTask;
    }

    public Task<int> DeleteAllAsync(CancellationToken cancellationToken = default)
    {
        var count = Days.Count;
        Days.Clear();
        changes?.Notify();
        return Task.FromResult(count);
    }
}
