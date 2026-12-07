using Neapnote.Core.Analysis;
using Neapnote.Core.Modules;
using Neapnote.DevTools.Seed;

namespace Neapnote.DevTools.Tests;

/// <summary>
/// Sample data with a built-in effect ("poor sleep and high strain, crash after two days")
/// gives the matching hint. The seed writer switches every module on, so all of them are analysed.
/// </summary>
public class AnalysisSeedTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 31, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly IReadOnlySet<ModuleId> AllModules = Enum.GetValues<ModuleId>().ToHashSet();

    private static Dictionary<string, string> TagIds() =>
        SeedTags.Custom.Select((t, i) => (t.Name, Id: "c:" + (i + 1).ToString("x32"))).ToDictionary(x => x.Name, x => x.Id);

    private static AnalysisResult Analyse(SeedOptions options) =>
        AnalysisEngine.Run(new AnalysisInput(Now, Berlin, SeedGenerator.Generate(options, TagIds()).Entries, [], AllModules,
            HeartEnabled: false));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void The_seed_with_an_analysis_effect_gives_the_matching_hint(int seed)
    {
        var result = Analyse(SeedEffects.AnalysisEffect(Now, Berlin, seed));

        Assert.True(result.Progress.Unlocked);
        var pair = result.Hints.First(h => h.Second is not null);
        Assert.Equal("sleep.quality.low+strain.overall.high", pair.Key);
        Assert.Equal(2, pair.TypicalLag);
        Assert.True(pair.Strength >= HintStrength.Medium, pair.Strength.ToString());
        Assert.True(pair.CrashesWith >= AnalysisRules.MinAffectedCrashes);
        Assert.Equal(1, pair.First.Threshold);
    }

    [Fact]
    public void The_plain_seed_gives_no_clear_hint()
    {
        var result = Analyse(new SeedOptions(Now, Berlin, SeedEffects.AnalysisDays, 1, SpreadCrashes: true));

        Assert.True(result.Progress.Unlocked);
        Assert.DoesNotContain(result.Hints, h => h.Strength == HintStrength.Strong);
        Assert.DoesNotContain(result.Hints, h => h.Key == "sleep.quality.low+strain.overall.high");
    }

    private static AnalysisResult AnalyseWithHealth(SeedOptions options)
    {
        var entries = SeedGenerator.Generate(options, TagIds()).Entries;
        return AnalysisEngine.Run(new AnalysisInput(Now, Berlin, entries, SeedHealth.Generate(options, entries), AllModules,
            HeartEnabled: true));
    }

    /// <summary>Fixed before the first run: Health Connect values change nothing about the effect.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void With_health_values_the_seed_still_gives_the_matching_hint(int seed)
    {
        var result = AnalyseWithHealth(SeedEffects.AnalysisEffect(Now, Berlin, seed));

        Assert.True(result.Progress.Unlocked);
        Assert.Contains(result.Family, h => h.Key.StartsWith("hc.", StringComparison.Ordinal));
        var pair = result.Hints.First(h => h.Second is not null);
        Assert.Equal("sleep.quality.low+strain.overall.high", pair.Key);
        Assert.Equal(2, pair.TypicalLag);
        Assert.True(pair.Strength >= HintStrength.Medium, pair.Strength.ToString());
    }

    [Fact]
    public void With_health_values_the_plain_seed_gives_no_hint_on_the_effect_pair()
    {
        var result = AnalyseWithHealth(new SeedOptions(Now, Berlin, SeedEffects.AnalysisDays, 1, SpreadCrashes: true));

        Assert.True(result.Progress.Unlocked);
        Assert.DoesNotContain(result.Hints, h => h.Key == "sleep.quality.low+strain.overall.high");
        Assert.DoesNotContain(result.Hints, h => h.Strength == HintStrength.Strong);
    }

    [Fact]
    public void Spread_crashes_reach_over_the_range_without_overlapping()
    {
        var plan = SeedGenerator.Generate(new SeedOptions(Now, Berlin, SeedEffects.AnalysisDays, 4, SpreadCrashes: true), TagIds());
        var crashes = plan.Entries.Where(e => e.Module == ModuleId.Crash)
            .Select(e => (Neapnote.Core.Entries.CrashPayload)e.Payload)
            .OrderBy(c => c.StartUtc)
            .ToList();

        Assert.True(crashes.Count >= 20, crashes.Count.ToString());
        for (var i = 1; i < crashes.Count; i++)
        {
            Assert.True(crashes[i].StartUtc >= (crashes[i - 1].EndUtc ?? DateTimeOffset.MaxValue));
        }
    }
}
