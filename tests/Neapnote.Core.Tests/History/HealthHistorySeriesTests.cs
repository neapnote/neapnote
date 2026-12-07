using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.History;
using Neapnote.Core.Modules;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.History;

public class HealthHistorySeriesTests
{
    private const string Garmin = "com.garmin.android.apps.connectmobile";
    private static readonly DateOnly From = new(2026, 10, 22);
    private static readonly DateOnly To = new(2026, 10, 28);

    private static DateOnly D(int day) => new(2026, 10, day);

    private static HealthValue V(double value) => new(value, Garmin);

    private static Dictionary<DateOnly, HealthDay> Days(params HealthDay[] days) => days.ToDictionary(d => d.Day);

    [Fact]
    public void A_day_without_a_value_is_a_gap_not_zero()
    {
        var days = Days(new HealthDay(D(23)) { Steps = V(3619) }, new HealthDay(D(25)) { Steps = V(0) });

        var steps = HealthHistorySeries.Of(ModuleId.Movement, From, To, days).Single();

        Assert.Equal([null, 3619, null, 0, null, null, null], steps.Values);
        Assert.True(steps.FromHealth);
        Assert.Equal(SeriesKind.Bar, steps.Kind);
    }

    [Fact]
    public void Series_without_any_value_in_the_period_are_left_out()
    {
        var days = Days(new HealthDay(D(23)) { Steps = V(10), Distance = V(2500) }, new HealthDay(D(10)) { FloorsClimbed = V(3) });

        var movement = HealthHistorySeries.Of(ModuleId.Movement, From, To, days);

        Assert.Equal(["HistorySeries_HealthSteps", "HistorySeries_HealthDistance"], movement.Select(s => s.LabelKey));
        Assert.Equal(2.5, movement[1].Values[1]);
        Assert.Equal(SeriesUnit.Kilometers, movement[1].Unit);
    }

    [Fact]
    public void Sleep_shows_the_time_asleep_in_hours_with_the_stages_of_each_day()
    {
        var stages = new Dictionary<SleepStageKind, TimeSpan> { [SleepStageKind.Deep] = TimeSpan.FromMinutes(80) };
        var days = Days(new HealthDay(D(24))
        {
            Sleep = new SleepSummary(TimeSpan.FromMinutes(450), TimeSpan.FromMinutes(480), stages,
                new DateTimeOffset(2026, 10, 23, 22, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 10, 24, 6, 0, 0, TimeSpan.Zero), Garmin),
        });

        var sleep = HealthHistorySeries.Of(ModuleId.Sleep, From, To, days).Single();

        Assert.Equal(7.5, sleep.Values[2]);
        Assert.Equal(SeriesUnit.Hours, sleep.Unit);
        Assert.Same(stages, sleep.SleepStages![2]);
        Assert.Null(sleep.SleepStages[0]);
    }

    [Fact]
    public void Heart_values_are_lines_on_fixed_axes_and_keep_values_outside()
    {
        var days = Days(new HealthDay(D(22)) { RestingHeartRate = V(38), MaxHeartRate = V(150) }, new HealthDay(D(23)) { HrvMean = V(42) });

        var heart = HealthHistorySeries.Heart(From, To, days);

        Assert.Equal(["HistorySeries_HealthRestingHeartRate", "HistorySeries_HealthHrv", "HistorySeries_HealthMaxHeartRate"],
            heart.Select(s => s.LabelKey));
        Assert.All(heart, s => Assert.Equal(SeriesKind.Line, s.Kind));
        Assert.All(heart, s => Assert.Null(s.Module));
        Assert.Equal(new ValueRange(40, 100), heart[0].Axis);
        Assert.Equal(new ValueRange(0, 150), heart[1].Axis);
        Assert.Equal(new ValueRange(60, 200), heart[2].Axis);
        // The value itself is kept; the chart puts it on the edge.
        Assert.Equal(38, heart[0].Values[0]);
    }

    [Fact]
    public void Every_health_kind_is_shown_in_the_history()
    {
        Assert.DoesNotContain(HealthKinds.All, k => !HealthHistorySeries.IsShown(k));
    }

    [Fact]
    public void A_module_with_only_health_values_gets_its_card_below_its_own_series()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 10, 28, 10, 0, 0, TimeSpan.Zero), TimeZoneInfo.Utc);
        var entries = new List<Entry> { Entry.Create(D(23), new SleepPayload { Quality = 4 }, clock) };
        var window = new HistoryWindow(From, To, entries, [], 0);
        var days = Days(new HealthDay(D(23)) { Steps = V(10), Hydration = V(1.5) },
            new HealthDay(D(24)) { Sleep = new SleepSummary(TimeSpan.FromHours(7), TimeSpan.FromHours(7),
                new Dictionary<SleepStageKind, TimeSpan>(), new DateTimeOffset(2026, 10, 23, 23, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 10, 24, 6, 0, 0, TimeSpan.Zero), Garmin) });

        var modules = HistorySeries.Build(window, days);

        Assert.Equal([ModuleId.Sleep, ModuleId.Movement, ModuleId.Hydration], modules.Select(m => m.Module));
        Assert.Single(modules[0].Series);
        Assert.Single(modules[0].Health);
        Assert.Empty(modules[1].Series);
        Assert.Equal("HistorySeries_HealthSteps", modules[1].Health.Single().LabelKey);
        Assert.Empty(HistorySeries.Build(window).Single().Health);
    }
}
