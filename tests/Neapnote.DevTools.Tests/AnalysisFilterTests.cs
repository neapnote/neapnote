using System.Text.Json;
using System.Text.Json.Serialization;
using Neapnote.Core.Analysis;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.DevTools.Seed;

namespace Neapnote.DevTools.Tests;

/// <summary>
/// The analysis loads only <see cref="AnalysisModules.ToLoad"/> in the range plus all crashes. On seed data with every
/// module (notes, pain and symptoms included) that gives the same result as all entries, for several module choices.
/// </summary>
public class AnalysisFilterTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 31, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    private static readonly JsonSerializerOptions Json = new()
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public static TheoryData<ModuleId[]> Choices() => new()
    {
        Enum.GetValues<ModuleId>(),
        Enum.GetValues<ModuleId>().Where(m => m != ModuleId.Crash).ToArray(),
        new[] { ModuleId.Sleep, ModuleId.Strain, ModuleId.Note },
        new[] { ModuleId.Sleep, ModuleId.Strain, ModuleId.Pain, ModuleId.Symptoms, ModuleId.Crash },
        new[] { ModuleId.Note },
        Array.Empty<ModuleId>(),
    };

    [Theory]
    [MemberData(nameof(Choices))]
    public void The_filtered_entries_give_the_same_result_as_all_entries(ModuleId[] modules)
    {
        var tags = SeedTags.Custom.Select((t, i) => (t.Name, Id: "c:" + (i + 1).ToString("x32")))
            .ToDictionary(x => x.Name, x => x.Id);
        var all = SeedGenerator.Generate(SeedEffects.AnalysisEffect(Now, Berlin, 1), tags).Entries;
        Assert.Contains(all, e => e.Module == ModuleId.Note);
        Assert.Contains(all, e => e.Module == ModuleId.Pain);
        Assert.Contains(all, e => e.Module == ModuleId.Symptoms);

        var enabled = modules.ToHashSet();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Now, Berlin).DateTime);
        var first = today.AddDays(-(AnalysisRules.RangeDays - 1));
        var load = AnalysisModules.ToLoad(enabled);
        // The same selection as IEntryRepository.GetRangeOfModulesAsync(first, today, load, Always).
        var filtered = all.Where(e => (e.Day >= first && e.Day <= today && load.Contains(e.Module))
                                      || e.Module == AnalysisModules.Always).ToList();
        Assert.True(filtered.Count < all.Count);

        var expected = Run(all, enabled);
        var actual = Run(filtered, enabled);

        Assert.Equal(JsonSerializer.Serialize(expected, Json), JsonSerializer.Serialize(actual, Json));
        if (enabled.SetEquals(Enum.GetValues<ModuleId>()))
        {
            // The comparison covers progress, usable days, the family with a, c, p, q and the hints.
            Assert.True(expected.Progress.Unlocked);
            Assert.NotEmpty(expected.Family);
            Assert.NotEmpty(expected.Hints);
        }
    }

    private static AnalysisResult Run(IReadOnlyList<Entry> entries, IReadOnlySet<ModuleId> enabled) =>
        AnalysisEngine.Run(new AnalysisInput(Now, Berlin, entries, [], enabled, HeartEnabled: false));
}
