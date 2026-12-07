using Neapnote.Core.Health;

namespace Neapnote.Core.Backup;

/// <summary>
/// Which raw health values fit into a backup: whole days, newest first, until the count or the byte
/// budget would be exceeded. Older days keep only their day values, so health values never make an export fail.
/// </summary>
public static class BackupHealthBudget
{
    /// <summary>
    /// The first day whose raw values are kept, or <c>null</c> when none fit (or there are none).
    /// </summary>
    /// <param name="sizeOf">Bytes a sample adds to the document.</param>
    public static DateOnly? KeepFrom(IEnumerable<HealthSample> samples, Func<HealthSample, long> sizeOf, long budgetBytes,
        int maxCount)
    {
        DateOnly? keepFrom = null;
        long bytes = 0;
        long count = 0;
        foreach (var day in samples.GroupBy(s => s.Day).OrderByDescending(g => g.Key))
        {
            var dayBytes = day.Sum(sizeOf);
            var dayCount = day.Count();
            if (bytes + dayBytes > budgetBytes || count + dayCount > maxCount)
            {
                break;
            }

            bytes += dayBytes;
            count += dayCount;
            keepFrom = day.Key;
        }

        return keepFrom;
    }

    /// <summary>The first day of the newer half of the days in <paramref name="samples"/> (to shrink further).</summary>
    public static DateOnly? NewerHalf(IEnumerable<HealthSample> samples)
    {
        var days = samples.Select(s => s.Day).Distinct().OrderDescending().ToList();
        return days.Count <= 1 ? null : days[days.Count / 2 - 1];
    }
}
