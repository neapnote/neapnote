using Neapnote.Core.Analysis;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Analysis;

/// <summary>Crash review: window, baseline, spread floor, rows, "new" and "only on crash days".</summary>
public class CrashReviewTests
{
    private const int CrashAgo = 10;

    private static readonly IReadOnlySet<ModuleId> Modules = new HashSet<ModuleId>
    {
        ModuleId.Strain, ModuleId.Nutrition, ModuleId.Symptoms, ModuleId.Pain, ModuleId.Crash,
    };

    /// <summary>Strain on every day from 120 days ago up to the day before the crash, alternating 4 and 5.</summary>
    private static Diary Steady(Func<int, int>? strain = null)
    {
        var diary = new Diary();
        for (var ago = 120; ago > CrashAgo; ago--)
        {
            diary.Day(ago, new StrainPayload { Overall = strain?.Invoke(ago) ?? 4 + ago % 2 });
        }

        return diary.Crash(CrashAgo);
    }

    private static int Window(int k) => CrashAgo + 3 - k; // k = 0, 1, 2 → oldest to newest window day

    private static CrashReview Review(Diary diary, IReadOnlySet<ModuleId>? modules = null) =>
        Assert.Single(AnalysisEngine.Run(diary.Input(modules: modules ?? Modules)).CrashReviews);

    /// <summary>The review of the crash <see cref="CrashAgo"/> days ago when there are earlier ones.</summary>
    private static CrashReview Latest(Diary diary) =>
        AnalysisEngine.Run(diary.Input(modules: Modules)).CrashReviews.First(r => r.StartDay == Diary.Today.AddDays(-CrashAgo));

    private static AnalysisInput InputWith(Diary diary) => diary.Input(modules: Modules);

    [Fact]
    public void A_number_far_from_the_average_of_the_90_days_before_the_window_is_a_row()
    {
        var review = Review(Steady(ago => ago <= CrashAgo + 3 ? 8 : 4 + ago % 2));

        var row = Assert.Single(review.Rows);
        Assert.Equal("strain.overall", row.Key);
        Assert.Equal(8, row.WindowMean);
        Assert.Equal(4.5, row.BaselineMean, 1);
        // Alternating 4 and 5: every 3-day mean is 4 1/3 or 4 2/3, so that is the usual range.
        Assert.Equal(13 / 3.0, row.BandLow, 9);
        Assert.Equal(14 / 3.0, row.BandHigh, 9);
        Assert.Equal(1, row.Score); // no baseline stretch had as much
        Assert.Equal([8, 8, 8], row.Days);
        Assert.Equal((0, 10), (row.AxisMin, row.AxisMax));
        Assert.Equal(Diary.Today.AddDays(-CrashAgo), review.StartDay);
        Assert.Equal(Diary.Today.AddDays(-CrashAgo - 3), review.WindowFirst);
        Assert.Equal(Diary.Today.AddDays(-CrashAgo - 1), review.WindowLast);
    }

    [Fact]
    public void The_baseline_is_the_usable_days_of_the_90_days_before_the_window()
    {
        // Days before the 90 days and the window itself never enter the average.
        var review = Review(Steady(ago => ago > CrashAgo + 93 ? 10 : ago <= CrashAgo + 3 ? 8 : 4));

        Assert.Equal(90, review.UsableDays);
        var row = Assert.Single(review.Rows);
        Assert.Equal(4, row.BaselineMean);
        Assert.Equal(88, row.BaselineWindows);
    }

    [Fact]
    public void Fewer_than_14_usable_days_give_no_review()
    {
        var diary = new Diary();
        for (var ago = CrashAgo + 3 + 14; ago > CrashAgo; ago--)
        {
            diary.Day(ago, new StrainPayload { Overall = ago <= CrashAgo + 3 ? 9 : 4 });
        }

        diary.Crash(CrashAgo);
        var enough = Review(diary);
        Assert.Equal(14, enough.UsableDays);
        Assert.False(enough.TooFewDays);
        Assert.Single(enough.Rows);

        diary.Entries.RemoveAt(0); // the oldest baseline day
        var few = Review(diary);
        Assert.Equal(13, few.UsableDays);
        Assert.True(few.TooFewDays);
        Assert.Empty(few.Rows);
        Assert.Empty(few.New);
    }

    [Fact]
    public void A_single_window_day_with_a_value_is_never_compared()
    {
        var diary = Steady(ago => ago == Window(2) ? 10 : 4 + ago % 2);
        diary.Entries.RemoveAll(e => e.Day == Diary.Today.AddDays(-Window(0)) || e.Day == Diary.Today.AddDays(-Window(1)));

        Assert.Empty(Review(diary).Rows);
    }

    [Fact]
    public void Crash_days_and_the_two_recovery_days_after_an_earlier_crash_are_not_part_of_the_window()
    {
        // An earlier crash 15 days ago, recovery 14 and 13: the oldest window day (13) is left out.
        var diary = Steady(ago => ago <= CrashAgo + 3 ? 9 : 4 + ago % 2).Crash(CrashAgo + 5);

        var row = Assert.Single(Latest(diary).Rows);
        Assert.Equal([null, 9, 9], row.Days);
    }

    [Fact]
    public void The_spread_floor_keeps_small_differences_out()
    {
        // No spread at all in the baseline: 5.67 is less than one step away, 6.33 more.
        Assert.Empty(Review(Steady(ago => ago == Window(0) ? 7 : 5)).Rows);
        var row = Assert.Single(Review(Steady(ago => ago is CrashAgo + 3 or CrashAgo + 2 ? 7 : 5)).Rows);

    }

    [Fact]
    public void Rows_are_ordered_by_how_rare_they_are()
    {
        // Strain 6 occurred once for three days in the baseline (1 of 88 stretches as high); a symptom this strong never.
        var diary = Steady(ago => ago <= CrashAgo + 3 || ago is 60 or 59 or 58 ? 6 : 4);
        for (var ago = 120; ago > CrashAgo; ago--)
        {
            diary.Day(ago, new SymptomsPayload { Items = [new SymptomItem { TagId = "fatigue", Intensity = ago <= CrashAgo + 3 ? 9 : 2 }] });
        }

        var review = Review(diary);
        Assert.Equal(["symptoms.max", "strain.overall"], review.Rows.Select(r => r.Key));
    }

    [Fact]
    public void A_value_that_more_than_5_percent_of_stretches_reached_does_not_show()
    {
        // Strain 7 for three days every 15 days: 6 of 88 stretches (6.8 %) had a mean of 7, ties count as "as high".
        Assert.Empty(Review(Steady(ago => ago <= CrashAgo + 3 || (ago - CrashAgo) % 15 is 0 or 1 or 2 ? 7 : 4)).Rows);
        // Every 30 days: 3 of 88 (3.4 %), a row.
        Assert.Single(Review(Steady(ago => ago <= CrashAgo + 3 || (ago - CrashAgo) % 30 is 0 or 1 or 2 ? 7 : 4)).Rows);
    }

    [Fact]
    public void A_yes_no_feature_shows_only_more_often()
    {
        // Coffee on every baseline day and on none of the window days: no row ("less often" would read like advice).
        var less = Steady();
        for (var ago = 120; ago > CrashAgo + 3; ago--)
        {
            less.Day(ago, new NutritionPayload { Tags = ["coffee"] });
        }

        for (var ago = CrashAgo + 3; ago > CrashAgo; ago--)
        {
            less.Day(ago, new NutritionPayload { MealCount = 3 });
        }

        Assert.DoesNotContain(Review(less).Rows, r => r.Key == "nutrition.tags:coffee");

        // Coffee on every 7th baseline day and on 2 of the 3 window days: a row.
        var more = Steady();
        for (var ago = 120; ago > CrashAgo; ago--)
        {
            var coffee = ago > CrashAgo + 3 ? ago % 7 == 0 : ago != Window(1);
            more.Day(ago, coffee ? new NutritionPayload { Tags = ["coffee"] } : new NutritionPayload { MealCount = 3 });
        }

        var row = Assert.Single(Review(more).Rows, r => r.Key == "nutrition.tags:coffee");
        Assert.Equal((2, 3), (row.DaysWith, row.DaysKnown));

    }

    /// <summary>Coffee on the baseline days where <paramref name="coffee"/> says so and on 2 of the 3 window days.</summary>
    private static CrashReviewRow? CoffeeRow(Func<int, bool> coffee)
    {
        var diary = Steady();
        for (var ago = 120; ago > CrashAgo; ago--)
        {
            var with = ago > CrashAgo + 3 ? coffee(ago) : ago != Window(1);
            diary.Day(ago, with ? new NutritionPayload { Tags = ["coffee"] } : new NutritionPayload { MealCount = 3 });
        }

        return Review(diary).Rows.SingleOrDefault(r => r.Key == "nutrition.tags:coffee");
    }

    [Fact]
    public void Two_of_three_days_show_against_a_random_pattern_of_about_18_percent()
    {
        // Independent days at 18 %: "2 or 3 of 3" happens in about 8.6 % of the stretches, below 10 %. A band edge
        // would sit on the step 2/3 here and never show it.
        // 16 of the 90 baseline days (18 %), chosen at random with a fixed seed.
        var random = new Random(7);
        var chosen = Enumerable.Range(CrashAgo + 4, 90).OrderBy(_ => random.Next()).Take(16).ToHashSet();
        var days = Enumerable.Range(CrashAgo + 4, 117).ToDictionary(ago => ago, chosen.Contains);

        var row = CoffeeRow(ago => days[ago]);
        Assert.NotNull(row);
        Assert.Equal((2, 3), (row.DaysWith, row.DaysKnown));
    }

    [Fact]
    public void Two_of_three_days_do_not_show_where_they_are_usual()
    {
        // Coffee every other day: every second stretch has 2 of 3.
        Assert.Null(CoffeeRow(ago => ago % 2 == 0));
    }

    [Fact]
    public void A_feature_never_logged_in_the_90_days_is_new_and_not_compared()
    {
        var diary = Steady();
        diary.Day(Window(1), Symptom("nausea")).Day(Window(2), Symptom("nausea"));

        var review = Review(diary);
        Assert.Equal(["symptoms.items:nausea"], review.New.Select(f => f.Key));
        Assert.Empty(review.OnlyCrashDays);
        Assert.DoesNotContain(review.Rows, r => r.Key == "symptoms.items:nausea");
    }

    [Fact]
    public void A_feature_logged_once_on_a_baseline_day_is_compared()
    {
        var diary = Steady();
        diary.Day(CrashAgo + 40, Symptom("nausea")).Day(Window(1), Symptom("nausea")).Day(Window(2), Symptom("nausea"));

        var review = Review(diary);
        Assert.Empty(review.New);
        Assert.Empty(review.OnlyCrashDays);
        Assert.Contains(review.Rows, r => r.Key == "symptoms.items:nausea");
    }

    [Fact]
    public void A_feature_logged_only_on_crash_or_recovery_days_gets_its_own_line()
    {
        // An earlier crash 50 days ago: nausea on its day and on a recovery day, never on a baseline day.
        var diary = Steady().Crash(CrashAgo + 50);
        diary.Day(CrashAgo + 50, Symptom("nausea")).Day(CrashAgo + 48, Symptom("nausea"))
            .Day(Window(1), Symptom("nausea")).Day(Window(2), Symptom("nausea"));

        var review = Latest(diary);
        Assert.Equal(["symptoms.items:nausea"], review.OnlyCrashDays.Select(f => f.Key));
        Assert.Empty(review.New);
        Assert.DoesNotContain(review.Rows, r => r.Key == "symptoms.items:nausea");
    }

    [Fact]
    public void Symptoms_and_pain_count_as_none_only_on_recorded_days_of_an_enabled_module()
    {
        var diary = new Diary()
            .Day(5, new StrainPayload { Overall = 3 })
            .Day(4, new SymptomsPayload { Items = [new SymptomItem { TagId = "fatigue", Intensity = 6 }, new SymptomItem { TagId = "nausea" }] })
            .Day(3, new PainPayload { Regions = [new PainRegion { RegionId = "head", Intensity = 4 }, new PainRegion { RegionId = "neck", Kinds = ["dull"] }] })
            .Day(2, new SymptomsPayload { Items = [new SymptomItem { TagId = "nausea" }] });
        var first = Diary.Today.AddDays(-9);
        bool[] recorded = [false, false, false, false, true, true, true, true, false, false];

        var features = FeatureExtractor.ExtractReview(first, 10, diary.Entries, Modules, recorded).ToDictionary(f => f.Feature.Key);

        Assert.Equal(["symptoms.max", "pain.max", "pain.count", "symptoms.items:fatigue", "symptoms.items:nausea"], features.Keys);
        Assert.Equal([null, null, null, null, 0, 6, 0, null, null, null], features["symptoms.max"].Values);
        Assert.Equal([null, null, null, null, 0, 0, 4, 0, null, null], features["pain.max"].Values);
        Assert.Equal([null, null, null, null, 0, 0, 2, 0, null, null], features["pain.count"].Values);
        Assert.Equal([null, null, null, null, 0, 1, 0, 0, null, null], features["symptoms.items:fatigue"].Values);
        Assert.Equal([null, null, null, null, 0, 1, 0, 1, null, null], features["symptoms.items:nausea"].Values);

        var without = FeatureExtractor.ExtractReview(first, 10, diary.Entries, new HashSet<ModuleId> { ModuleId.Strain }, recorded);
        Assert.Empty(without);
    }

    [Fact]
    public void A_review_per_crash_day_latest_first_also_while_locked_and_for_a_running_crash()
    {
        // Two crash days (two crashes on the same day are one), so the hints are still locked.
        var diary = Steady().Crash(CrashAgo, hour: 18);
        for (var ago = CrashAgo; ago >= 0; ago--)
        {
            diary.Day(ago, new StrainPayload { Overall = 4 });
        }

        diary.Crash(2, days: null);
        var result = AnalysisEngine.Run(InputWith(diary));

        Assert.False(result.Progress.Unlocked);
        Assert.Equal([2, CrashAgo], result.CrashReviews.Select(r => Diary.Today.DayNumber - r.StartDay.DayNumber));
    }

    [Fact]
    public void Near_the_start_of_the_range_the_baseline_is_shorter()
    {
        var diary = new Diary();
        var crashAgo = AnalysisRules.RangeDays - 1 - 40; // 40 days after the first day of the range
        for (var ago = AnalysisRules.RangeDays - 1; ago > crashAgo; ago--)
        {
            diary.Day(ago, new StrainPayload { Overall = 4 });
        }

        diary.Crash(crashAgo);
        var review = Assert.Single(AnalysisEngine.Run(InputWith(diary)).CrashReviews);

        Assert.Equal(37, review.UsableDays); // index 0..36 of the range
    }

    [Fact]
    public void Every_number_feature_has_a_spread_floor()
    {
        var keys = FeatureExtractor.NumberKeys.Concat(FeatureExtractor.ReviewNumberKeys).Order(StringComparer.Ordinal);
        Assert.Equal(keys, AnalysisRules.ReviewSpreadFloors.Keys.Order(StringComparer.Ordinal));
        Assert.All(AnalysisRules.ReviewScales.Keys, k => Assert.Contains(k, AnalysisRules.ReviewSpreadFloors.Keys));
    }

    [Fact]
    public void The_band_quantile_puts_a_new_stretch_outside_with_the_nominal_chance()
    {
        // Rank p·(n + 1): with 19 values the 5 % mark is the smallest and the 95 % mark the largest value, so a new
        // value from the same distribution lies outside with 1/20 + 1/20 = 10 %.
        var sorted = Enumerable.Range(1, 19).Select(i => (double)i).ToList();
        Assert.Equal(1, CrashReviewBuilder.Quantile(sorted, 0.05));
        Assert.Equal(19, CrashReviewBuilder.Quantile(sorted, 0.95));
        Assert.Equal(10, CrashReviewBuilder.Quantile(sorted, 0.5));
        Assert.Equal(1, CrashReviewBuilder.Quantile([1, 2, 3], 0.05)); // clamped
        Assert.Equal(1.5, CrashReviewBuilder.Quantile([1, 2, 3, 4, 5, 6, 7, 8, 9], 0.15), 9); // rank 1.5
    }

    private static SymptomsPayload Symptom(string id) => new() { Items = [new SymptomItem { TagId = id, Intensity = 3 }] };
}
