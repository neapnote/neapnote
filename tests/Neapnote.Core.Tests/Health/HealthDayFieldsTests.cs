using System.Reflection;
using Neapnote.Core.Health;
using static Neapnote.Core.Tests.Health.HealthSamples;

namespace Neapnote.Core.Tests.Health;

public class HealthDayFieldsTests
{
    private static readonly DateOnly Day = new(2026, 11, 6);

    private static readonly PropertyInfo[] Fields = typeof(HealthDay)
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.CanWrite && p.Name != nameof(HealthDay.Day))
        .ToArray();

    /// <summary>A day with every field set, through reflection so a new field is set too.</summary>
    private static HealthDay Full()
    {
        var day = new HealthDay(Day);
        foreach (var field in Fields)
        {
            field.SetValue(day, field.PropertyType == typeof(SleepSummary)
                ? new SleepSummary(TimeSpan.FromHours(7), TimeSpan.FromHours(8), new Dictionary<SleepStageKind, TimeSpan>(),
                    Utc(2026, 11, 5, 22), Utc(2026, 11, 6, 6), Garmin)
                : new HealthValue(1, Garmin));
        }

        return day;
    }

    [Fact]
    public void Every_kind_feeds_exactly_one_field_and_every_field_one_kind()
    {
        var full = Full();
        var fed = new List<string>();
        foreach (var kind in HealthKinds.All)
        {
            var copied = new HealthDay(Day).WithFieldOf(full, kind);
            var set = Fields.Where(f => f.GetValue(copied) is not null).Select(f => f.Name).ToList();
            fed.Add(Assert.Single(set));
        }

        Assert.Equal(Fields.Select(f => f.Name).Order(), fed.Order());
    }

    [Fact]
    public void Copying_a_field_leaves_the_others()
    {
        var target = Full();
        var copied = target.WithFieldOf(new HealthDay(Day), HealthDataKind.Steps);

        Assert.Null(copied.Steps);
        Assert.Equal(Fields.Length - 1, Fields.Count(f => f.GetValue(copied) is not null));
    }

    [Fact]
    public void A_training_reaches_into_the_next_day_other_kinds_do_not()
    {
        Assert.Equal([(Day, HealthDataKind.ExerciseSession), (Day.AddDays(1), HealthDataKind.ExerciseSession)],
            HealthDayFields.Reach(Day, HealthDataKind.ExerciseSession));
        Assert.Equal([(Day, HealthDataKind.SleepSession)], HealthDayFields.Reach(Day, HealthDataKind.SleepSession));
    }
}
