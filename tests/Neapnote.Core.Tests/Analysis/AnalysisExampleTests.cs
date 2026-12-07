using Neapnote.Core.Analysis;

namespace Neapnote.Core.Tests.Analysis;

/// <summary>
/// The texts of "How the analysis works" say some figures in words ("three times", "on average about one", "rarely"); these
/// tests hold the words to the computed examples.
/// </summary>
public class AnalysisExampleTests
{
    [Fact]
    public void The_hint_is_three_times_as_often_and_medium()
    {
        var example = AnalysisExample.Hint;

        Assert.Equal(3, example.ExpectedCrashes, 12);
        Assert.Equal(3, example.Lift, 12);
        Assert.Equal(0.00039, example.P, 5);
        Assert.Equal(4, Math.Round(example.P * 10_000));
        Assert.True(example.P * AnalysisExample.Checks < 0.1, "rarely by chance, even with all the checks");
        Assert.Equal(0.039, example.Q, 3);
        Assert.Equal(HintStrength.Medium, example.Strength);
    }

    [Fact]
    public void The_counterexample_is_more_than_twice_as_often_with_about_one_such_result_by_chance()
    {
        var example = AnalysisExample.NoHint;

        Assert.InRange(example.Lift, 2.0001, 2.9999);
        Assert.Equal(1, Math.Round(example.P * AnalysisExample.Checks));
        Assert.Equal(1, example.Q);
        Assert.Equal(HintStrength.None, example.Strength);
    }

    [Fact]
    public void The_frequent_feature_is_hardly_more_often_even_before_every_crash()
    {
        var example = AnalysisExample.Frequent;

        Assert.Equal(94, Math.Round(example.Expected * 100));
        Assert.Equal(1, example.Share);
        Assert.InRange(example.Lift, 1.0, 1.1);
        Assert.Equal(HintStrength.None, example.Strength);
    }
}
