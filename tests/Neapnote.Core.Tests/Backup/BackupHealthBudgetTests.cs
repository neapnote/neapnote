using Neapnote.Core.Backup;
using Neapnote.Core.Health;
using static Neapnote.Core.Tests.Health.HealthSamples;

namespace Neapnote.Core.Tests.Backup;

public class BackupHealthBudgetTests
{
    private static readonly DateOnly Day = new(2026, 11, 2);

    /// <summary>Two samples on each of <paramref name="days"/> days ending with <see cref="Day"/>.</summary>
    private static List<HealthSample> Samples(int days) =>
        [.. Enumerable.Range(0, days).SelectMany(d => new[]
        {
            Value(HealthDataKind.Steps, 1, Utc(2026, 11, 2, 9).AddDays(-d)),
            Value(HealthDataKind.Steps, 2, Utc(2026, 11, 2, 10).AddDays(-d)),
        })];

    [Fact]
    public void Whole_days_are_kept_newest_first_while_they_fit()
    {
        // 10 bytes per sample, 20 per day: 65 bytes hold three days.
        Assert.Equal(Day.AddDays(-2), BackupHealthBudget.KeepFrom(Samples(5), _ => 10, 65, int.MaxValue));
    }

    [Fact]
    public void Everything_fits_means_the_oldest_day()
    {
        Assert.Equal(Day.AddDays(-4), BackupHealthBudget.KeepFrom(Samples(5), _ => 10, 10_000, int.MaxValue));
    }

    [Fact]
    public void A_day_is_never_split()
    {
        // 30 bytes: one day (20) fits, the second would need 40.
        Assert.Equal(Day, BackupHealthBudget.KeepFrom(Samples(5), _ => 10, 30, int.MaxValue));
        Assert.Null(BackupHealthBudget.KeepFrom(Samples(5), _ => 10, 19, int.MaxValue));
    }

    [Fact]
    public void The_count_limit_also_cuts_whole_days()
    {
        Assert.Equal(Day.AddDays(-1), BackupHealthBudget.KeepFrom(Samples(5), _ => 0, long.MaxValue, 5));
    }

    [Fact]
    public void Without_samples_nothing_is_kept()
    {
        Assert.Null(BackupHealthBudget.KeepFrom([], _ => 1, 100, 100));
    }

    [Fact]
    public void The_newer_half_keeps_half_of_the_days()
    {
        Assert.Equal(Day.AddDays(-1), BackupHealthBudget.NewerHalf(Samples(5)));
        Assert.Equal(Day, BackupHealthBudget.NewerHalf(Samples(2)));
        Assert.Null(BackupHealthBudget.NewerHalf(Samples(1)));
    }
}
