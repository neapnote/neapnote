using Neapnote.Core.Analysis;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Analysis;

/// <summary>Hidden features: hiding filters the display, the analysis stays as it is.</summary>
public class AnalysisVisibilityTests
{
    // The 730-day effect data (poor sleep and high strain, crash after 2 days): many pairs, companions left out.
    private static readonly AnalysisResult Effect = AnalysisEngine.Run(
        SyntheticData.Build(new SyntheticOptions(1, 730, Phi: 0.3, PushRate: 0.12, EffectChance: 0.6)));

    private static HashSet<string> Set(params string[] keys) => new(keys, StringComparer.Ordinal);

    private static IEnumerable<string> FeatureKeys(AnalysisHint hint) =>
        hint.Second is { } second ? [hint.First.Feature.Key, second.Feature.Key] : [hint.First.Feature.Key];

    [Fact]
    public void Hiding_a_feature_removes_every_hint_with_it_and_keeps_the_rest_in_order()
    {
        var keys = Effect.Hints.SelectMany(FeatureKeys).Distinct().ToList();
        Assert.True(keys.Count >= 2);

        foreach (var key in keys)
        {
            var visible = AnalysisVisibility.Hints(Effect.Hints, Set(key));

            Assert.True(visible.Count < Effect.Hints.Count);
            Assert.Equal(Effect.Hints.Where(h => !FeatureKeys(h).Contains(key)), visible);
        }
    }

    [Fact]
    public void A_pair_disappears_with_either_half_and_a_number_with_both_quarters()
    {
        var pair = Effect.Hints.First(h => h.Second is not null);
        var quarters = Effect.Family.Where(h => h.Second is null && h.First.Feature.Continuous)
            .GroupBy(h => h.First.Feature.Key).First(g => g.Select(h => h.First.Cut).Distinct().Count() == 2);

        Assert.DoesNotContain(pair, AnalysisVisibility.Hints([pair], Set(pair.First.Feature.Key)));
        Assert.DoesNotContain(pair, AnalysisVisibility.Hints([pair], Set(pair.Second!.Feature.Key)));
        Assert.Empty(AnalysisVisibility.Hints(quarters.ToList(), Set(quarters.Key)));
    }

    [Fact]
    public void Nothing_moves_up_a_pair_left_out_by_the_companion_rule_stays_out()
    {
        // Pairs that would have a strength but share a half with a better ranked pair are left out (companion rule).
        var shown = Effect.Hints.Where(h => h.Second is not null).ToList();
        var leftOut = Effect.Family.Where(h => h.Second is not null && h.Strength != HintStrength.None && !Effect.Hints.Contains(h))
            .ToList();
        Assert.NotEmpty(leftOut);

        foreach (var companion in leftOut)
        {
            // Hide the half of the displacing pair that the companion does not share: the companion still stays out.
            var displacing = shown.First(s => FeatureKeys(s).Intersect(FeatureKeys(companion)).Any());
            var other = FeatureKeys(displacing).Except(FeatureKeys(companion)).First();

            var visible = AnalysisVisibility.Hints(Effect.Hints, Set(other));

            Assert.DoesNotContain(companion, visible);
            Assert.DoesNotContain(displacing, visible);
        }
    }

    [Fact]
    public void Hiding_leaves_the_result_and_its_family_unchanged()
    {
        var family = Effect.Family.ToList();
        var hints = Effect.Hints.ToList();

        _ = AnalysisVisibility.Hints(Effect.Hints, Set(Effect.Hints[0].First.Feature.Key));
        foreach (var review in Effect.CrashReviews)
        {
            _ = AnalysisVisibility.Review(review, Set(review.Rows.Select(r => r.Key).ToArray()));
        }

        Assert.Equal(family, Effect.Family);
        Assert.Equal(hints, Effect.Hints);
    }

    [Fact]
    public void The_review_loses_hidden_rows_new_and_crash_day_features_and_counts_the_rest()
    {
        var review = Effect.CrashReviews.First(r => r.Rows.Count >= 2);
        var hidden = review.Rows[0].Key;
        var news = new[] { Feature("nutrition.tags:alcohol"), Feature("symptoms.items:nausea") };
        var withNew = review with { New = news, OnlyCrashDays = news };

        var filtered = AnalysisVisibility.Review(withNew, Set(hidden, "symptoms.items:nausea"));

        Assert.Equal(review.Rows.Skip(1), filtered.Rows);
        Assert.Equal(["nutrition.tags:alcohol"], filtered.New.Select(f => f.Key));
        Assert.Equal(["nutrition.tags:alcohol"], filtered.OnlyCrashDays.Select(f => f.Key));
        Assert.True(filtered.HasLines);
    }

    [Fact]
    public void A_review_with_every_line_hidden_has_no_lines()
    {
        var review = Effect.CrashReviews.First(r => r.HasLines);
        var keys = review.Rows.Select(r => r.Key).Concat(review.New.Select(f => f.Key)).Concat(review.OnlyCrashDays.Select(f => f.Key));

        Assert.False(AnalysisVisibility.Review(review, Set(keys.ToArray())).HasLines);
    }

    [Fact]
    public void Hints_and_reviews_use_the_same_key_for_the_same_feature()
    {
        var hintFeatures = Effect.Family.SelectMany(h => h.Second is { } s ? new[] { h.First.Feature, s.Feature } : [h.First.Feature])
            .GroupBy(f => f.Key).ToDictionary(g => g.Key, g => g.First());
        var reviewFeatures = Effect.CrashReviews.SelectMany(r => r.Rows.Select(row => row.Feature).Concat(r.New).Concat(r.OnlyCrashDays))
            .ToList();
        var shared = reviewFeatures.Where(f => hintFeatures.ContainsKey(f.Key)).ToList();

        // The review compares the very features of the analysis; symptoms and pain only exist in the review.
        Assert.NotEmpty(shared);
        Assert.All(shared, f => Assert.Same(hintFeatures[f.Key], f));
        Assert.All(hintFeatures.Keys, k => Assert.False(k.StartsWith("symptoms.", StringComparison.Ordinal) || k.StartsWith("pain.", StringComparison.Ordinal)));

        // One hidden key removes the feature in both places.
        var key = shared[0].Key;
        Assert.DoesNotContain(AnalysisVisibility.Hints(Effect.Family, Set(key)), h => FeatureKeys(h).Contains(key));
        Assert.All(Effect.CrashReviews, r => Assert.DoesNotContain(AnalysisVisibility.Review(r, Set(key)).Rows, row => row.Key == key));
    }

    [Fact]
    public void Stored_keys_are_cleaned_sorted_and_limited()
    {
        string?[] stored = ["strain.overall", null, "", "  ", "hc.steps", "strain.overall", new string('x', AnalysisVisibility.MaxKeyLength + 1)];

        Assert.Equal(["hc.steps", "strain.overall"], AnalysisVisibility.Normalize(stored));
        Assert.Empty(AnalysisVisibility.Normalize(null));
        Assert.Equal(AnalysisVisibility.MaxKeys,
            AnalysisVisibility.Normalize(Enumerable.Range(0, AnalysisVisibility.MaxKeys + 10).Select(i => $"x.f:{i}")).Count);
    }

    [Theory]
    [InlineData("sleep.quality", ModuleId.Sleep, "quality", null, true)]
    [InlineData("symptoms.max", ModuleId.Symptoms, "max", null, true)]
    [InlineData("hydration.fluidSufficient:no", ModuleId.Hydration, "fluidSufficient", "no", false)]
    [InlineData("medication.items:c:00000000000000000000000000000001", ModuleId.Medication, "items", "c:00000000000000000000000000000001", false)]
    public void A_stored_key_gives_its_feature_also_without_a_result(string key, ModuleId module, string field, string? option, bool continuous)
    {
        var feature = AnalysisVisibility.FeatureOf(key)!;

        Assert.Equal((key, module, field, option, continuous), (feature.Key, feature.Module!.Value, feature.Field, feature.Option, feature.Continuous));
    }

    [Theory]
    [InlineData("hc.restingHeartRate")]
    public void A_health_key_is_a_number_without_module(string key)
    {
        var feature = AnalysisVisibility.FeatureOf(key)!;

        Assert.Equal((FeatureOrigin.Health, (ModuleId?)null, "restingHeartRate", true), (feature.Origin, feature.Module, feature.Field, feature.Continuous));
    }

    [Theory]
    [InlineData("")]
    [InlineData("sleep")]
    [InlineData("sleep.")]
    [InlineData(".quality")]
    [InlineData("unknown.field")]
    [InlineData("sleep.quality:")]
    [InlineData("hc.steps:yes")]
    [InlineData("a.b.c")]
    public void A_value_that_is_no_feature_key_gives_no_feature(string key) => Assert.Null(AnalysisVisibility.FeatureOf(key));

    [Fact]
    public void Every_feature_of_the_analysis_comes_back_from_its_key()
    {
        var features = Effect.Family.SelectMany(h => h.Second is { } s ? new[] { h.First.Feature, s.Feature } : [h.First.Feature])
            .Concat(Effect.CrashReviews.SelectMany(r => r.Rows.Select(row => row.Feature)))
            .DistinctBy(f => f.Key);

        Assert.All(features, f =>
        {
            var parsed = AnalysisVisibility.FeatureOf(f.Key)!;
            Assert.Equal((f.Field, f.Option, f.Continuous, f.Origin), (parsed.Field, parsed.Option, parsed.Continuous, parsed.Origin));
            if (f.Origin == FeatureOrigin.Entry)
            {
                Assert.Equal(f.Module, parsed.Module);
            }
        });
    }

    private static AnalysisFeature Feature(string key) => AnalysisVisibility.FeatureOf(key)!;
}
