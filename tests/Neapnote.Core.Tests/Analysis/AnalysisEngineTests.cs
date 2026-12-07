using Neapnote.Core.Analysis;
using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Analysis;

public class AnalysisEngineTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 30, 20, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 6, 30);
    private static readonly DateOnly First = Today.AddDays(-(AnalysisRules.RangeDays - 1));

    private static int Index(int daysAgo) => AnalysisRules.RangeDays - 1 - daysAgo;

    [Fact]
    public void The_result_names_the_first_recorded_day()
    {
        var diary = new Diary().Day(40, new EnergyPayload { Overall = 3 }).Day(5, new SleepPayload { Quality = 2 })
            .Day(60, new NotePayload { Text = "a note alone records no day" }).Crash(50);

        Assert.Equal(Diary.Today.AddDays(-40), AnalysisEngine.Run(diary.Input()).FirstRecordedDay);
        Assert.Null(AnalysisEngine.Run(new Diary().Crash(3).Input()).FirstRecordedDay);
    }

    [Fact]
    public void Locked_until_28_recorded_days_and_3_crashes()
    {
        var diary = new Diary();
        for (var ago = 40; ago >= 14; ago--)
        {
            diary.Day(ago, new StrainPayload { Overall = 5 });
        }

        diary.Crash(30).Crash(20).Crash(10);
        var locked = AnalysisEngine.Run(diary.Input());

        Assert.Equal(27, locked.Progress.RecordedDays);
        Assert.Equal(1, locked.Progress.DaysMissing);
        Assert.False(locked.Progress.Unlocked);
        Assert.Empty(locked.Family);

        diary.Day(13, new StrainPayload { Overall = 5 });
        Assert.True(AnalysisEngine.Run(diary.Input()).Progress.Unlocked);
    }

    [Fact]
    public void Crashes_beginning_on_the_same_day_count_once_for_the_unlock()
    {
        var diary = new Diary();
        for (var ago = 40; ago >= 1; ago--)
        {
            diary.Day(ago, new StrainPayload { Overall = 5 });
        }

        diary.Crash(30).Crash(30, hour: 18).Crash(20);
        var locked = AnalysisEngine.Run(diary.Input());

        Assert.Equal(2, locked.Progress.Crashes);
        Assert.Equal(1, locked.Progress.CrashesMissing);
        Assert.False(locked.Progress.Unlocked);
        Assert.Empty(locked.Family);

        diary.Crash(10);
        var unlocked = AnalysisEngine.Run(diary.Input());

        Assert.Equal(3, unlocked.Progress.Crashes);
        Assert.True(unlocked.Progress.Unlocked);
    }

    [Fact]
    public void Crashes_notes_disabled_modules_and_health_values_do_not_make_a_recorded_day()
    {
        var diary = new Diary()
            .Day(5, new NotePayload { Text = "x" })
            .Day(4, new CyclePayload { Menstruating = true })
            .Day(3, new StrainPayload { Overall = 2 })
            .Crash(2);

        // Cycle is switched off here.
        var input = diary.Input(health: [new HealthDay(Today.AddDays(-6)) { Steps = new HealthValue(10, "a") }]);
        var result = AnalysisEngine.Run(input);

        Assert.Equal(1, result.Progress.RecordedDays);
        Assert.Equal(1, result.Progress.Crashes);
    }

    [Fact]
    public void Crash_days_the_two_days_after_and_days_without_a_known_window_are_not_usable()
    {
        var diary = new Diary();
        for (var ago = 30; ago >= 0; ago--)
        {
            if (ago is not (16 or 15 or 14))
            {
                diary.Day(ago, new StrainPayload { Overall = 5 });
            }
        }

        diary.Crash(25, days: 2); // 25, 24, then recovery 23, 22
        var timeline = AnalysisEngine.Timeline.Build(diary.Input(), First, AnalysisRules.RangeDays);

        bool Usable(int ago) => timeline.Usable[Index(ago)];
        Assert.True(Usable(26));
        Assert.False(Usable(25));
        Assert.False(Usable(24));
        Assert.False(Usable(23));
        Assert.False(Usable(22));
        Assert.True(Usable(21));
        Assert.False(Usable(17)); // nothing recorded on 16, 15, 14 and no crash began: unknown
        Assert.True(Usable(18));
        Assert.True(Usable(3));
        Assert.False(Usable(2)); // the window reaches beyond today
        Assert.True(timeline.InCrash[Index(24)]);
        Assert.False(timeline.InCrash[Index(23)]);
    }

    [Fact]
    public void A_running_crash_excludes_every_day_up_to_today()
    {
        var diary = new Diary();
        for (var ago = 20; ago >= 0; ago--)
        {
            diary.Day(ago, new StrainPayload { Overall = 5 });
        }

        diary.Crash(8, days: null);
        var timeline = AnalysisEngine.Timeline.Build(diary.Input(), First, AnalysisRules.RangeDays);

        Assert.True(timeline.Usable[Index(9)]);
        Assert.All(Enumerable.Range(0, 9), ago => Assert.True(timeline.InCrash[Index(ago)]));
    }

    [Fact]
    public void The_test_counts_crashes_and_crashes_on_the_same_day_are_one()
    {
        var diary = new Diary();
        for (var ago = 100; ago >= 41; ago--)
        {
            diary.Day(ago, new NutritionPayload { Tags = ago % 10 == 2 ? ["coffee"] : ["sugar"] });
        }

        diary.Crash(90).Crash(80).Crash(70).Crash(60).Crash(60, hour: 18).Crash(50);
        var result = AnalysisEngine.Run(diary.Input());

        var coffee = Assert.Single(result.Family, h => h.Key == "nutrition.tags:coffee");
        Assert.Equal(5, result.Progress.Crashes);
        Assert.Equal(5, coffee.CrashesWith);
        Assert.Equal(5, coffee.CrashesKnown);
        Assert.Equal([0, 5, 0], coffee.CrashesByLag);
        Assert.Equal(2, coffee.TypicalLag);
        Assert.InRange(coffee.ExpectedShare, 0.01, 0.99);
        Assert.Equal(1 / coffee.ExpectedShare, coffee.Lift, 12);
        Assert.Equal(Neapnote.Core.Analysis.Statistics.Binomial.Greater(5, 5, coffee.ExpectedShare), coffee.P);
    }

    [Fact]
    public void A_condition_seen_only_before_crashes_gets_a_finite_lift_and_p()
    {
        // Coffee on five days, each directly before a three-day crash, and on no other day: none of the other
        // possible start days had it before, so the test assumes half a day.
        var diary = new Diary();
        var coffee = new HashSet<int>();
        var inCrash = new HashSet<int>();
        for (var i = 0; i < 5; i++)
        {
            var day = 120 - i * 10;
            coffee.Add(day);
            diary.Crash(day - 1, days: 3);
            inCrash.UnionWith([day - 1, day - 2, day - 3]);
        }

        for (var ago = 130; ago >= 5; ago--)
        {
            if (!inCrash.Contains(ago))
            {
                diary.Day(ago, new NutritionPayload { Tags = coffee.Contains(ago) ? ["coffee"] : ["sugar"] });
            }
        }

        var hint = Assert.Single(AnalysisEngine.Run(diary.Input()).Family, h => h.Key == "nutrition.tags:coffee");

        const int otherDays = 97;
        const double tested = AnalysisRules.MinExpectedHits / otherDays;
        Assert.Equal(5, hint.CrashesWith);
        Assert.Equal(5, hint.CrashesKnown);
        Assert.Equal(0, hint.ExpectedShare);
        Assert.Equal(1 / tested, hint.Lift, 9);
        Assert.Equal(1, hint.P / Math.Pow(tested, 5), 9);
        Assert.Equal(HintStrength.Strong, hint.Strength);
    }

    [Fact]
    public void The_tested_share_is_at_least_half_a_day()
    {
        Assert.Equal(0.1, AnalysisRules.TestShare(0, 5), 12);
        Assert.Equal(0.25, AnalysisRules.TestShare(3, 12), 12);
        Assert.Equal(1, AnalysisRules.TestShare(0, 0));
    }

    [Theory]
    [InlineData(5, HintStrength.Strong)]
    [InlineData(30, HintStrength.Medium)]
    [InlineData(80, HintStrength.Weak)]
    [InlineData(150, HintStrength.None)]
    public void Three_of_three_against_no_one_of_five_other_days_depends_on_the_number_of_checks(int checks,
        HintStrength strength)
    {
        var share = AnalysisRules.TestShare(0, 5);
        var p = Neapnote.Core.Analysis.Statistics.Binomial.Greater(3, 3, share);
        var q = Neapnote.Core.Analysis.Statistics.BenjaminiHochberg.Adjust([p, .. Enumerable.Repeat(1.0, checks - 1)])[0];

        Assert.Equal(0.001, p, 12);
        Assert.Equal(10, 1 / share, 12);
        Assert.Equal(strength, AnalysisRules.StrengthOf(q, 1 / share));
    }

    [Fact]
    public void A_quarter_cut_aims_at_a_quarter_and_copes_with_ties()
    {
        var values = Repeat(1, 10).Concat(Repeat(2, 15)).Concat(Repeat(3, 30)).Concat(Repeat(4, 30)).Concat(Repeat(5, 15)).ToList();

        Assert.Equal(2, AnalysisEngine.QuarterCut(values, low: true));
        Assert.Equal(5, AnalysisEngine.QuarterCut(values, low: false));
        Assert.Null(AnalysisEngine.QuarterCut(Repeat(1, 60).Concat(Repeat(2, 40)).ToList(), low: true));
    }

    [Fact]
    public void Features_come_only_from_enabled_modules_and_health_values_only_when_given()
    {
        var day = Today.AddDays(-1);
        var entries = new Diary()
            .Day(1, new SleepPayload { Quality = 3 })
            .Day(1, new StrainPayload { Overall = 4 })
            .Entries;
        HealthDay[] health =
        [
            new(day) { Steps = new HealthValue(3000, "a"), RestingHeartRate = new HealthValue(60, "a"), Distance = new HealthValue(2, "a") },
        ];

        var keys = Keys(FeatureExtractor.Extract(First, AnalysisRules.RangeDays, entries, health,
            new HashSet<ModuleId> { ModuleId.Sleep, ModuleId.Movement }, heartEnabled: false));
        var withHeart = Keys(FeatureExtractor.Extract(First, AnalysisRules.RangeDays, entries, health,
            new HashSet<ModuleId> { ModuleId.Sleep }, heartEnabled: true));
        var healthOff = Keys(FeatureExtractor.Extract(First, AnalysisRules.RangeDays, entries, [],
            new HashSet<ModuleId> { ModuleId.Sleep, ModuleId.Movement }, heartEnabled: true));

        Assert.Equal(["sleep.quality", "hc.steps"], keys);
        Assert.Equal(["sleep.quality", "hc.restingHeartRate"], withHeart);
        Assert.Equal(["sleep.quality"], healthOff);
    }

    [Fact]
    public void A_tag_is_no_only_on_days_with_an_entry_and_activities_only_on_days_with_an_activity()
    {
        var entries = new Diary()
            .Day(3, new NutritionPayload { Tags = ["coffee"] })
            .Day(2, new NutritionPayload { MealCount = 3 })
            .Day(3, new MovementPayload { Activities = [new ActivityItem { TagId = "walking" }] })
            .Day(2, new MovementPayload { Rating = 3 })
            .Day(1, new MovementPayload { Activities = [new ActivityItem { TagId = "cycling" }] })
            .Entries;

        var features = FeatureExtractor.Extract(First, AnalysisRules.RangeDays, entries, [],
            new HashSet<ModuleId> { ModuleId.Nutrition, ModuleId.Movement }, false).ToDictionary(f => f.Feature.Key);

        var coffee = features["nutrition.tags:coffee"].Values;
        var walking = features["movement.activities:walking"].Values;
        Assert.Equal([1, 0, null], new[] { coffee[Index(3)], coffee[Index(2)], coffee[Index(1)] });
        Assert.Equal([1, null, 0], new[] { walking[Index(3)], walking[Index(2)], walking[Index(1)] });
    }

    [Fact]
    public void Toggles_point_at_the_answer_fixed_in_advance()
    {
        var entries = new Diary()
            .Day(2, new HydrationPayload { FluidSufficient = false, SaltSufficient = true })
            .Day(1, new CyclePayload { Menstruating = true, Phase = "menstrual" })
            .Entries;

        var features = FeatureExtractor.Extract(First, AnalysisRules.RangeDays, entries, [],
            new HashSet<ModuleId> { ModuleId.Hydration, ModuleId.Cycle }, false).ToDictionary(f => f.Feature.Key);

        Assert.Equal(1, features["hydration.fluidSufficient:no"].Values[Index(2)]);
        Assert.Equal(0, features["hydration.saltSufficient:no"].Values[Index(2)]);
        Assert.Equal(1, features["cycle.menstruating:yes"].Values[Index(1)]);
        Assert.Equal(1, features["cycle.phase:menstrual"].Values[Index(1)]);
        Assert.Equal(0, features["cycle.phase:luteal"].Values[Index(1)]);
    }

    [Fact]
    public void Health_values_are_rounded_to_what_the_page_shows()
    {
        HealthDay[] health =
        [
            new(Today.AddDays(-2))
            {
                Sleep = new SleepSummary(TimeSpan.FromMinutes(335.4), TimeSpan.FromHours(7), new Dictionary<SleepStageKind, TimeSpan>(), Now, Now, "a"),
                Steps = new HealthValue(2400.5, "a"), WheelchairPushes = new HealthValue(10.2, "a"),
                ActiveMinutes = new HealthValue(44.6, "a"), ActiveCalories = new HealthValue(1199.5, "a"),
                NutritionCalories = new HealthValue(1800.49, "a"), Hydration = new HealthValue(1.254, "a"),
                RestingHeartRate = new HealthValue(67.5, "a"), HrvMean = new HealthValue(28.4, "a"),
                MaxHeartRate = new HealthValue(140.7, "a"),
            },
            new(Today.AddDays(-1))
            {
                Sleep = new SleepSummary(TimeSpan.FromMinutes(335.5), TimeSpan.FromHours(7), new Dictionary<SleepStageKind, TimeSpan>(), Now, Now, "a"),
                Hydration = new HealthValue(1.256, "a"),
            },
        ];
        var modules = new HashSet<ModuleId> { ModuleId.Sleep, ModuleId.Movement, ModuleId.Nutrition, ModuleId.Hydration };

        var values = FeatureExtractor.Extract(First, AnalysisRules.RangeDays, [], health, modules, heartEnabled: true)
            .ToDictionary(f => f.Feature.Key, f => f.Values.Where(v => v is not null).ToArray());

        Assert.Equal([335.0, 336.0], values["hc.sleep"]);
        Assert.Equal([2401.0], values["hc.steps"]);
        Assert.Equal([10.0], values["hc.wheelchairPushes"]);
        Assert.Equal([45.0], values["hc.activeMinutes"]);
        Assert.Equal([1200.0], values["hc.activeCalories"]);
        Assert.Equal([1800.0], values["hc.nutritionCalories"]);
        Assert.Equal([1.25, 1.26], values["hc.hydration"]);
        Assert.Equal([68.0], values["hc.restingHeartRate"]);
        Assert.Equal([28.0], values["hc.hrv"]);
        Assert.Equal([141.0], values["hc.maxHeartRate"]);
    }

    [Theory]
    [InlineData(2.675, 2.68)]
    [InlineData(1.005, 1.01)]
    [InlineData(0.285, 0.29)]
    [InlineData(0.125, 0.13)]
    [InlineData(2.665, 2.67)]
    [InlineData(1.004, 1.0)]
    [InlineData(0.0049, 0.0)]
    [InlineData(0.0051, 0.01)]
    [InlineData(1.0049999, 1.0)]
    public void Litres_exactly_on_a_half_round_up(double litres, double expected) =>
        Assert.Equal(expected, FeatureExtractor.Hundredths(litres));

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.01)]
    [InlineData(0.29)]
    [InlineData(1.15)]
    [InlineData(2.675)]
    [InlineData(4.999)]
    public void Rounded_litres_are_exact_hundredths(double litres)
    {
        var rounded = FeatureExtractor.Hundredths(litres)!.Value;

        // The shortest text of the value has at most two decimals, so the display shows the value itself.
        var text = rounded.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(!text.Contains('.') || text.Length - text.IndexOf('.') - 1 <= 2, text);
        Assert.True(Math.Abs(rounded - litres) <= 0.005 + 1e-12);
    }

    [Fact]
    public void Same_construct_features_share_it()
    {
        var entries = new Diary().Day(1, new SleepPayload { DurationMinutes = 400 }).Entries;
        HealthDay[] health =
        [
            new(Today.AddDays(-1))
            {
                Sleep = new SleepSummary(TimeSpan.FromHours(7), TimeSpan.FromHours(8), new Dictionary<SleepStageKind, TimeSpan>(), Now, Now, "a"),
            },
        ];

        var features = FeatureExtractor.Extract(First, AnalysisRules.RangeDays, entries, health,
            new HashSet<ModuleId> { ModuleId.Sleep }, false).ToDictionary(f => f.Feature.Key);

        Assert.Equal(features["sleep.durationMinutes"].Feature.Construct, features["hc.sleep"].Feature.Construct);
    }

    [Fact]
    public void Pairs_come_from_the_lead_values_and_never_join_one_construct()
    {
        var result = AnalysisEngine.Run(SyntheticData.Build(new SyntheticOptions(3)));
        var pairs = result.Family.Where(h => h.Second is not null).ToList();
        string[] pool = ["energy.overall", "sleep.quality", "strain.overall", "movement.rating", "hc.sleep", "hc.steps"];

        Assert.NotEmpty(pairs);
        Assert.True(pairs.Count <= AnalysisRules.PairCandidates * (AnalysisRules.PairCandidates - 1) / 2);
        Assert.True(result.Family.Count <= AnalysisRules.MaxHypotheses);
        Assert.All(pairs, h =>
        {
            Assert.Contains(h.First.Feature.Key, pool);
            Assert.Contains(h.Second!.Feature.Key, pool);
            Assert.NotEqual(h.First.Feature.Construct, h.Second.Feature.Construct);
        });
        Assert.Equal("energy.overall.low+sleep.quality.low", pairs[0].Key);
    }

    [Fact]
    public void Module_order_and_detail_level_do_not_change_the_family()
    {
        var input = SyntheticData.Build(new SyntheticOptions(5));
        var settings = SyntheticData.Modules.Select((m, i) => new ModuleSettings(m, true, i, DetailLevel.Minimal)).ToList();
        var reordered = settings.AsEnumerable().Reverse()
            .Select((m, i) => m with { Order = i, DetailLevel = DetailLevel.Detailed })
            .Append(new ModuleSettings(ModuleId.Pain, false, 99, DetailLevel.Standard));

        var a = AnalysisEngine.Run(input with { EnabledModules = AnalysisInput.EnabledOf(settings) });
        var b = AnalysisEngine.Run(input with { EnabledModules = AnalysisInput.EnabledOf(reordered) });

        Assert.Equal(a.Family.Select(h => (h.Key, h.P)), b.Family.Select(h => (h.Key, h.P)));
    }

    [Theory]
    [InlineData(0.005, 2.5, HintStrength.Strong)]
    [InlineData(0.005, 1.8, HintStrength.Medium)]
    [InlineData(0.04, 3.0, HintStrength.Medium)]
    [InlineData(0.08, 1.3, HintStrength.Weak)]
    [InlineData(0.08, 1.2, HintStrength.None)]
    [InlineData(0.11, 5.0, HintStrength.None)]
    public void Strength_needs_both_q_and_lift(double q, double lift, HintStrength expected)
    {
        Assert.Equal(expected, AnalysisRules.StrengthOf(q, lift));
    }

    private static IEnumerable<double> Repeat(double value, int count) => Enumerable.Repeat(value, count);

    private static List<string> Keys(IReadOnlyList<FeatureValues> features) => features.Select(f => f.Feature.Key).ToList();

    [Fact]
    public void A_day_with_only_pain_or_symptoms_is_recorded_and_stays_in_the_loaded_entries()
    {
        var diary = new Diary();
        diary.Day(26, new StrainPayload { Overall = 5 })
            .Day(25, new PainPayload { Regions = [new PainRegion { RegionId = "kneeLeft", Intensity = 4 }] })
            .Day(16, new StrainPayload { Overall = 5 })
            .Day(15, new SymptomsPayload { Items = [new SymptomItem { TagId = "brainFog", Intensity = 3 }] })
            .Day(6, new StrainPayload { Overall = 5 })
            .Day(5, new NotePayload { Text = "n" })
            .Crash(30).Crash(20).Crash(10);
        var all = Enum.GetValues<ModuleId>().ToHashSet();
        var load = AnalysisModules.ToLoad(all);
        var loaded = diary.Entries.Where(e => load.Contains(e.Module) || e.Module == AnalysisModules.Always).ToList();

        var full = AnalysisEngine.Run(diary.Input(modules: all));
        var filtered = AnalysisEngine.Run(diary.Input(modules: all) with { Entries = loaded });

        // Pain and symptoms make their days recorded; the note does not.
        Assert.Equal(5, full.Progress.RecordedDays);
        // Strain 26 and 16: the pain and symptom days make the window known. Strain 6 has only the note after it.
        Assert.Equal(2, full.UsableDays);
        Assert.Equal(full.Progress, filtered.Progress);
        Assert.Equal(full.UsableDays, filtered.UsableDays);
        Assert.DoesNotContain(loaded, e => e.Module == ModuleId.Note);

        // Without them the counts would differ: the filter must keep pain and symptoms.
        var without = diary.Entries.Where(e => e.Module is not ModuleId.Pain and not ModuleId.Symptoms).ToList();
        var missing = AnalysisEngine.Run(diary.Input(modules: all) with { Entries = without });
        Assert.Equal(3, missing.Progress.RecordedDays);
        Assert.Equal(0, missing.UsableDays);
    }

    [Fact]
    public void Stats_count_features_and_hypotheses_without_changing_the_result()
    {
        var input = SyntheticData.Build(new SyntheticOptions(1));

        var result = AnalysisEngine.Run(input, out var stats);
        var plain = AnalysisEngine.Run(input);

        Assert.True(result.Progress.Unlocked);
        Assert.Equal(result.Family.Count, stats.Hypotheses);
        Assert.Equal(FeatureExtractor.Extract(First, AnalysisRules.RangeDays, input.Entries, input.HealthDays,
            input.EnabledModules, input.HeartEnabled).Count, stats.Features);
        Assert.True(stats.FeaturesMs >= 0 && stats.StatisticsMs >= 0);
        Assert.Equal(plain.Hints.Select(h => (h.Key, h.Q)), result.Hints.Select(h => (h.Key, h.Q)));
        Assert.Equal(plain.Family.Select(h => (h.Key, h.P)), result.Family.Select(h => (h.Key, h.P)));
    }

    [Fact]
    public void Stats_while_locked_have_no_features_and_no_hypotheses()
    {
        var diary = new Diary().Day(3, new StrainPayload { Overall = 5 }).Crash(2);

        AnalysisEngine.Run(diary.Input(), out var stats);

        Assert.Equal(0, stats.Features);
        Assert.Equal(0, stats.Hypotheses);
        Assert.Equal(0, stats.StatisticsMs);
    }
}
