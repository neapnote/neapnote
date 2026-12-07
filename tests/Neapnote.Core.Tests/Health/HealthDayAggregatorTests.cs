using Neapnote.Core.Health;
using static Neapnote.Core.Tests.Health.HealthSamples;

namespace Neapnote.Core.Tests.Health;

public class HealthDayAggregatorTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly DateOnly Day = new(2026, 11, 6);
    private static readonly Dictionary<HealthDataKind, string> NoPreference = [];

    private static HealthDay One(IEnumerable<HealthSample> samples, IReadOnlyDictionary<HealthDataKind, string>? preferred = null) =>
        Assert.Single(HealthDayAggregator.Aggregate(samples, Day, Day, preferred ?? NoPreference, Berlin));

    [Fact]
    public void Every_day_of_the_range_is_returned_and_empty_days_stay_empty()
    {
        var days = HealthDayAggregator.Aggregate([], Day, Day.AddDays(2), NoPreference, Berlin);

        Assert.Equal([Day, Day.AddDays(1), Day.AddDays(2)], days.Select(d => d.Day));
        Assert.All(days, d => Assert.True(d.IsEmpty));
    }

    [Fact]
    public void Sleep_with_stages_counts_only_asleep_stages()
    {
        // 23:00–06:30 local: light 90, deep 60, REM 45, awake 10, light 95, deep 45, REM 60, light 45 minutes.
        var start = Utc(2026, 11, 5, 22);
        var sleep = Sleep(start, start.AddMinutes(450), day: Day, stages:
        [
            (0, 90, SleepStageKind.Light), (90, 150, SleepStageKind.Deep), (150, 195, SleepStageKind.Rem),
            (195, 205, SleepStageKind.Awake), (205, 300, SleepStageKind.Light), (300, 345, SleepStageKind.Deep),
            (345, 405, SleepStageKind.Rem), (405, 450, SleepStageKind.Light),
        ]);

        var summary = One([sleep]).Sleep!;

        Assert.Equal(TimeSpan.FromMinutes(440), summary.Asleep);
        Assert.Equal(TimeSpan.FromMinutes(450), summary.InBed);
        Assert.Equal(TimeSpan.FromMinutes(230), summary.Stages[SleepStageKind.Light]);
        Assert.Equal(TimeSpan.FromMinutes(105), summary.Stages[SleepStageKind.Deep]);
        Assert.Equal(TimeSpan.FromMinutes(105), summary.Stages[SleepStageKind.Rem]);
        Assert.Equal(TimeSpan.FromMinutes(10), summary.Stages[SleepStageKind.Awake]);
        Assert.True(summary.HasStages);
        Assert.Equal(Garmin, summary.Origin);
    }

    [Fact]
    public void Sleep_without_stages_counts_the_session()
    {
        var start = Utc(2026, 11, 5, 22);

        var summary = One([Sleep(start, start.AddHours(7), day: Day)]).Sleep!;

        Assert.Equal(TimeSpan.FromHours(7), summary.Asleep);
        Assert.False(summary.HasStages);
    }

    [Fact]
    public void A_night_over_the_end_of_summer_time_is_an_hour_longer()
    {
        // Berlin, 2026-10-25: 22:00 (+02:00) to 06:00 (+01:00) local is nine hours.
        var start = new DateTimeOffset(2026, 10, 24, 22, 0, 0, TimeSpan.FromHours(2)).ToUniversalTime();
        var end = new DateTimeOffset(2026, 10, 25, 6, 0, 0, TimeSpan.FromHours(1)).ToUniversalTime();
        var day = new DateOnly(2026, 10, 25);
        Assert.Equal(day, HealthDays.DayOf(HealthDataKind.SleepSession, start, end, 7200, 3600, Berlin));

        var summary = Assert.Single(HealthDayAggregator.Aggregate([Sleep(start, end, day: day)], day, day,
            NoPreference, Berlin)).Sleep!;

        Assert.Equal(TimeSpan.FromHours(9), summary.Asleep);
    }

    [Fact]
    public void A_nap_adds_to_the_night()
    {
        var night = Sleep(Utc(2026, 11, 5, 22), Utc(2026, 11, 6, 5), day: Day);
        var nap = Sleep(Utc(2026, 11, 6, 13), Utc(2026, 11, 6, 13, 40), day: Day);

        var summary = One([night, nap]).Sleep!;

        Assert.Equal(TimeSpan.FromMinutes(7 * 60 + 40), summary.Asleep);
        Assert.Equal(Utc(2026, 11, 5, 22), summary.StartUtc);
        Assert.Equal(Utc(2026, 11, 6, 13, 40), summary.EndUtc);
    }

    [Fact]
    public void Overlapping_sessions_of_one_source_count_once()
    {
        var full = Sleep(Utc(2026, 11, 5, 22), Utc(2026, 11, 6, 5), day: Day);
        var copy = Sleep(Utc(2026, 11, 5, 23), Utc(2026, 11, 6, 4), day: Day);

        Assert.Equal(TimeSpan.FromHours(7), One([full, copy]).Sleep!.Asleep);
    }

    [Fact]
    public void Sums_take_one_source_and_never_add_two()
    {
        var morning = Utc(2026, 11, 6, 8);
        var samples = new[]
        {
            Value(HealthDataKind.Steps, 1000, morning, day: Day),
            Value(HealthDataKind.Steps, 2000, morning.AddHours(1), day: Day),
            Value(HealthDataKind.Steps, 2900, morning, origin: Other, day: Day),
        };

        var day = One(samples);

        // Without a preference: the source with the most records that day.
        Assert.Equal(new HealthValue(3000, Garmin), day.Steps);
        Assert.Equal(new HealthValue(2900, Other),
            One(samples, new Dictionary<HealthDataKind, string> { [HealthDataKind.Steps] = Other }).Steps);
    }

    [Fact]
    public void A_preferred_source_without_data_that_day_falls_back()
    {
        var steps = Value(HealthDataKind.Steps, 1000, Utc(2026, 11, 6, 8), origin: Other, day: Day);

        var day = One([steps], new Dictionary<HealthDataKind, string> { [HealthDataKind.Steps] = Garmin });

        Assert.Equal(new HealthValue(1000, Other), day.Steps);
    }

    [Fact]
    public void Each_sum_kind_lands_in_its_value()
    {
        var t = Utc(2026, 11, 6, 8);
        var day = One(
        [
            Value(HealthDataKind.WheelchairPushes, 300, t, day: Day),
            Value(HealthDataKind.Distance, 2500, t, day: Day),
            Value(HealthDataKind.ElevationGained, 35, t, day: Day),
            Value(HealthDataKind.FloorsClimbed, 4, t, day: Day),
            Value(HealthDataKind.ActiveCaloriesBurned, 210, t, day: Day),
            Value(HealthDataKind.Nutrition, 640, t, day: Day),
            Value(HealthDataKind.Nutrition, 800, t.AddHours(5), day: Day),
            Value(HealthDataKind.Hydration, 0.25, t, day: Day),
            Value(HealthDataKind.Hydration, 0.5, t.AddHours(2), day: Day),
        ]);

        Assert.Equal(300, day.WheelchairPushes!.Value);
        Assert.Equal(2500, day.Distance!.Value);
        Assert.Equal(35, day.ElevationGained!.Value);
        Assert.Equal(4, day.FloorsClimbed!.Value);
        Assert.Equal(210, day.ActiveCalories!.Value);
        Assert.Equal(1440, day.NutritionCalories!.Value);
        Assert.Equal(0.75, day.Hydration!.Value);
        Assert.Null(day.Steps);
    }

    [Fact]
    public void Records_with_the_same_start_add_up()
    {
        // One record per item of a meal, all at the meal time; two of them equal.
        var t = Utc(2026, 11, 6, 8);
        var day = One(
        [
            Value(HealthDataKind.Nutrition, 150, t, day: Day),
            Value(HealthDataKind.Nutrition, 150, t, day: Day),
            Value(HealthDataKind.Nutrition, 90, t, day: Day),
            Value(HealthDataKind.Hydration, 0.25, t, day: Day),
            Value(HealthDataKind.Hydration, 0.25, t, day: Day),
        ]);

        Assert.Equal(390, day.NutritionCalories!.Value);
        Assert.Equal(0.5, day.Hydration!.Value);
    }

    [Fact]
    public void Heart_values_take_lowest_mean_and_highest()
    {
        var t = Utc(2026, 11, 6, 6);
        var day = One(
        [
            Value(HealthDataKind.RestingHeartRate, 61, t, TimeSpan.Zero, day: Day),
            Value(HealthDataKind.RestingHeartRate, 58, t.AddHours(3), TimeSpan.Zero, day: Day),
            Value(HealthDataKind.HeartRateVariabilityRmssd, 40, t, TimeSpan.Zero, day: Day),
            Value(HealthDataKind.HeartRateVariabilityRmssd, 50, t.AddHours(1), TimeSpan.Zero, day: Day),
            Series(HealthDataKind.HeartRate, t, day: Day, values: [62, 71, 128]),
            Series(HealthDataKind.HeartRate, t.AddHours(5), day: Day, values: [90, 132, 101]),
        ]);

        Assert.Equal(58, day.RestingHeartRate!.Value);
        Assert.Equal(45, day.HrvMean!.Value);
        Assert.Equal(132, day.MaxHeartRate!.Value);
    }

    [Fact]
    public void A_heart_rate_record_without_points_gives_no_maximum()
    {
        var empty = Series(HealthDataKind.HeartRate, Utc(2026, 11, 6, 6), day: Day);

        Assert.Null(One([empty]).MaxHeartRate);
    }

    [Fact]
    public void Active_minutes_split_at_local_midnight_and_merge_overlaps()
    {
        // 23:30–00:30 local (22:30–23:30 UTC on the 5th) and two overlapping sessions on the 6th.
        var overMidnight = Exercise(Utc(2026, 11, 5, 22, 30), TimeSpan.FromHours(1), day: Day.AddDays(-1));
        var a = Exercise(Utc(2026, 11, 6, 9), TimeSpan.FromMinutes(40), day: Day);
        var b = Exercise(Utc(2026, 11, 6, 9, 30), TimeSpan.FromMinutes(30), day: Day);

        var days = HealthDayAggregator.Aggregate([overMidnight, a, b], Day.AddDays(-1), Day, NoPreference, Berlin);

        Assert.Equal(30, days[0].ActiveMinutes!.Value);
        Assert.Equal(30 + 60, days[1].ActiveMinutes!.Value);
    }

    [Fact]
    public void Active_minutes_take_one_source()
    {
        var garmin = Exercise(Utc(2026, 11, 6, 9), TimeSpan.FromMinutes(40), day: Day);
        var other = Exercise(Utc(2026, 11, 6, 9), TimeSpan.FromMinutes(45), origin: Other, day: Day);

        var day = One([garmin, other], new Dictionary<HealthDataKind, string> { [HealthDataKind.ExerciseSession] = Other });

        Assert.Equal(new HealthValue(45, Other), day.ActiveMinutes);
    }

    [Fact]
    public void Local_midnight_in_a_dst_gap_moves_to_the_first_valid_time()
    {
        // Santiago (Chile) skips 00:00–01:00 on 2026-09-06.
        var santiago = TimeZoneInfo.FindSystemTimeZoneById("America/Santiago");

        var midnight = HealthDays.LocalMidnightUtc(new DateOnly(2026, 9, 6), santiago);

        Assert.Equal(new DateTimeOffset(2026, 9, 6, 4, 0, 0, TimeSpan.Zero), midnight);
    }
}

public class HealthSourcesTests
{
    [Fact]
    public void Automatic_takes_the_source_with_the_most_days()
    {
        var days = new Dictionary<string, int> { [Garmin] = 20, [Other] = 25 };

        Assert.Equal(Other, HealthSources.Automatic(days));
        Assert.Null(HealthSources.Automatic(new Dictionary<string, int>()));
        Assert.Null(HealthSources.Automatic(null));
    }

    [Fact]
    public void A_tie_is_broken_by_package_name()
    {
        Assert.Equal("a.first", HealthSources.Automatic(new Dictionary<string, int> { ["b.second"] = 3, ["a.first"] = 3 }));
    }

    [Fact]
    public void Resolve_prefers_explicit_choices()
    {
        var originDays = new Dictionary<HealthDataKind, IReadOnlyDictionary<string, int>>
        {
            [HealthDataKind.Steps] = new Dictionary<string, int> { [Garmin] = 30, [Other] = 2 },
            [HealthDataKind.SleepSession] = new Dictionary<string, int> { [Garmin] = 10 },
        };

        var resolved = HealthSources.Resolve(
            new Dictionary<HealthDataKind, string> { [HealthDataKind.Steps] = Other }, originDays);

        Assert.Equal(new Dictionary<HealthDataKind, string>
        {
            [HealthDataKind.Steps] = Other,
            [HealthDataKind.SleepSession] = Garmin,
        }, resolved);
    }
}
