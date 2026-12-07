using System.Globalization;
using System.Resources;
using Microsoft.Extensions.Localization;
using Neapnote.Core.Analysis;
using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Analysis;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Tests.Analysis;

/// <summary>A localizer fixed to one culture, independent of the thread.</summary>
internal sealed class FixedLocalizer(string culture) : IStringLocalizer<Strings>
{
    private static readonly ResourceManager Resources = new(typeof(Strings).FullName!, typeof(Strings).Assembly);

    public CultureInfo Culture { get; } = CultureInfo.GetCultureInfo(culture);

    public LocalizedString this[string name] =>
        Resources.GetString(name, Culture) is { } value ? new(name, value) : new(name, name, resourceNotFound: true);

    public LocalizedString this[string name, params object[] arguments] =>
        this[name] is { ResourceNotFound: false } found
            ? new(name, Neapnote.Ui.Localization.PluralFormat.Format(Culture, found.Value, arguments))
            : new(name, name, resourceNotFound: true);

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
}

internal static class AnalysisTestData
{
    public const string OwnTagId = "c:00000000000000000000000000000001";
    public static readonly DateOnly Today = new(2026, 10, 28);
    public static readonly DateOnly First = Today.AddDays(-(AnalysisRules.RangeDays - 1));

    /// <summary>Every feature the extractor can give: all modules, all catalog options, one own tag, all Health Connect values.</summary>
    public static IReadOnlyList<AnalysisFeature> AllFeatures()
    {
        var entries = new List<Entry>();
        var day = Today;
        void Add(ModulePayload payload)
        {
            day = day.AddDays(-1);
            var at = new DateTimeOffset(day.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
            entries.Add(new Entry { Id = Guid.NewGuid(), Day = day, CreatedUtc = at, UpdatedUtc = at, Payload = payload });
        }

        Add(new EnergyPayload { Overall = 3, Energy = 4, Mood = 5 });
        Add(new SleepPayload { Quality = 3, DurationMinutes = 400, Awakenings = 2 });
        Add(new StrainPayload { Overall = 3, Physical = 3, Cognitive = 3, Emotional = 3 });
        Add(new MovementPayload
        {
            Rating = 3,
            Activities = [.. ModuleCatalog.ActivityTags.Select(t => new ActivityItem { TagId = t.Id, DurationMinutes = 10 }),
                new ActivityItem { TagId = OwnTagId }],
        });
        Add(new NutritionPayload { Tags = [.. ModuleCatalog.NutritionTags.Select(t => t.Id), OwnTagId], MealCount = 3 });
        Add(new HydrationPayload { FluidSufficient = false, SaltSufficient = false, FluidMilliliters = 1500 });
        Add(new MedicationPayload { Items = [new MedicationItem { TagId = OwnTagId }] });
        foreach (var phase in ModuleCatalog.CyclePhases)
        {
            Add(new CyclePayload { Menstruating = true, Phase = phase.Id });
        }

        HealthDay[] health =
        [
            new(Today.AddDays(-1))
            {
                Sleep = new SleepSummary(TimeSpan.FromHours(7), TimeSpan.FromHours(8), new Dictionary<SleepStageKind, TimeSpan>(),
                    DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, "a"),
                Steps = new HealthValue(1, "a"), WheelchairPushes = new HealthValue(1, "a"), ActiveMinutes = new HealthValue(1, "a"),
                ActiveCalories = new HealthValue(1, "a"), NutritionCalories = new HealthValue(1, "a"), Hydration = new HealthValue(1, "a"),
                RestingHeartRate = new HealthValue(1, "a"), HrvMean = new HealthValue(1, "a"), MaxHeartRate = new HealthValue(1, "a"),
            },
        ];

        return FeatureExtractor.Extract(First, AnalysisRules.RangeDays, entries, health, Enum.GetValues<ModuleId>().ToHashSet(),
            heartEnabled: true).Select(f => f.Feature).ToList();
    }

    public static AnalysisFeature Feature(string key) => AllFeatures().Single(f => f.Key == key);

    public static AnalysisCondition Low(string key, double threshold) => new(Feature(key), ConditionCut.Low, threshold);

    public static AnalysisCondition High(string key, double threshold) => new(Feature(key), ConditionCut.High, threshold);

    public static AnalysisCondition Present(string key) => new(Feature(key), ConditionCut.Present, null);

    public static AnalysisHint Hint(AnalysisCondition first, AnalysisCondition? second = null, int a = 5, int c = 8,
        double p = 0.22, HintStrength strength = HintStrength.Medium, int[]? byLag = null, DayComparison? days = null,
        IReadOnlyList<LagComparison>? lags = null) =>
        new(first, second, a, c, p, a / (double)c / p, 0.001, 0.01, byLag ?? [1, 3, 1], strength,
            days ?? new DayComparison(40, 12, 400, 30, 4, 0.001), lags ?? []);

    public static AnalysisText Text(string culture, AppSettings? settings = null)
    {
        var l = new FixedLocalizer(culture);
        return new AnalysisText(l, l.Culture, settings ?? AppSettings.CreateDefaults());
    }
}
