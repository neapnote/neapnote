using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Analysis;

/// <summary>The values of one feature for each day of the range (index 0 = first day); <c>null</c> is a gap.</summary>
public sealed record FeatureValues(AnalysisFeature Feature, double?[] Values);

/// <summary>
/// Turns entries and Health Connect day values into features. The order of the result is fixed and
/// depends only on the catalog and on the data, never on the person's module order, detail level or hidden features:
/// own numbers in catalog order (lead field first within a module), Health Connect numbers, then yes/no features in
/// catalog order, own tags after the catalog ones sorted by id.
/// </summary>
public static class FeatureExtractor
{
    private sealed record Numeric(ModuleId? Module, string Field, FeatureOrigin Origin, string Construct, bool Lead,
        Func<ModulePayload, double?>? FromEntry = null, Func<HealthDay, double?>? FromHealth = null)
    {
        public string Key => Origin == FeatureOrigin.Health ? "hc." + Field : Module!.Value.ToKey() + "." + Field;
    }

    private static readonly Numeric[] OwnNumbers =
    [
        Own(ModuleId.Energy, "overall", p => ((EnergyPayload)p).Overall, lead: true),
        Own(ModuleId.Energy, "energy", p => ((EnergyPayload)p).Energy),
        Own(ModuleId.Energy, "mood", p => ((EnergyPayload)p).Mood),
        Own(ModuleId.Sleep, "quality", p => ((SleepPayload)p).Quality, lead: true),
        Own(ModuleId.Sleep, "durationMinutes", p => ((SleepPayload)p).DurationMinutes, construct: "sleepDuration"),
        Own(ModuleId.Sleep, "awakenings", p => ((SleepPayload)p).Awakenings),
        Own(ModuleId.Strain, "overall", p => ((StrainPayload)p).Overall, lead: true),
        Own(ModuleId.Strain, "physical", p => ((StrainPayload)p).Physical),
        Own(ModuleId.Strain, "cognitive", p => ((StrainPayload)p).Cognitive),
        Own(ModuleId.Strain, "emotional", p => ((StrainPayload)p).Emotional),
        Own(ModuleId.Movement, "rating", p => ((MovementPayload)p).Rating, lead: true),
        Own(ModuleId.Movement, "durationMinutes", p => MovementMinutes((MovementPayload)p), construct: "movementDuration"),
        Own(ModuleId.Nutrition, "mealCount", p => ((NutritionPayload)p).MealCount, construct: "meals"),
        Own(ModuleId.Hydration, "fluidMilliliters", p => ((HydrationPayload)p).FluidMilliliters, construct: "fluid"),
    ];

    // Lead values first in their fixed order (sleep, steps, resting pulse, HRV). Distance, floors, elevation and the
    // minutes per sleep stage are left out (close to steps resp. device estimates); pushes stand for steps.
    // Each value is rounded to what the page shows (whole minutes, 10 ml, whole numbers), so a threshold the engine
    // finds can be shown without including other days than the engine does. Own values are whole numbers already.
    private static readonly Numeric[] HealthNumbers =
    [
        Health(ModuleId.Sleep, "sleep", d => Whole(d.Sleep?.Asleep.TotalMinutes), "sleepDuration", lead: true),
        Health(ModuleId.Movement, "steps", d => Whole(d.Steps?.Value), lead: true),
        Health(null, "restingHeartRate", d => Whole(d.RestingHeartRate?.Value), lead: true),
        Health(null, "hrv", d => Whole(d.HrvMean?.Value), lead: true),
        Health(ModuleId.Movement, "wheelchairPushes", d => Whole(d.WheelchairPushes?.Value)),
        Health(ModuleId.Movement, "activeMinutes", d => Whole(d.ActiveMinutes?.Value), "movementDuration"),
        Health(ModuleId.Movement, "activeCalories", d => Whole(d.ActiveCalories?.Value)),
        Health(ModuleId.Nutrition, "nutritionCalories", d => Whole(d.NutritionCalories?.Value), "meals"),
        Health(ModuleId.Hydration, "hydration", d => Hundredths(d.Hydration?.Value), "fluid"),
        Health(null, "maxHeartRate", d => Whole(d.MaxHeartRate?.Value)),
    ];

    /// <summary>Rounded to a whole number, halves away from zero.</summary>
    internal static double? Whole(double? value) =>
        value is { } v ? Math.Round(v, MidpointRounding.AwayFromZero) : null;

    /// <summary>
    /// Litres rounded to 10 ml, halves away from zero, in decimal: 1.005 * 100 is 100.49999… as a double, so rounding
    /// the double would give 1.00. The conversion keeps 15 significant digits, which turns 1.005 back into 1.005;
    /// rounding to whole ml first would round twice (4.9 ml → 5 ml → 10 ml).
    /// </summary>
    internal static double? Hundredths(double? value) =>
        value is { } v ? (double)Math.Round((decimal)v, 2, MidpointRounding.AwayFromZero) : null;

    /// <param name="first">The first day of the range.</param>
    /// <param name="days">Length of the range.</param>
    /// <param name="entries">Entries (any module; crashes and notes are ignored here).</param>
    /// <param name="healthDays">Health Connect day values; empty while Health Connect is off.</param>
    /// <param name="enabledModules">Only these modules give features.</param>
    /// <param name="heartEnabled">Whether heart values are read (switch in <c>app.health</c>).</param>
    public static IReadOnlyList<FeatureValues> Extract(DateOnly first, int days, IReadOnlyList<Entry> entries,
        IReadOnlyList<HealthDay> healthDays, IReadOnlySet<ModuleId> enabledModules, bool heartEnabled)
    {
        var byModule = LatestPerDay(first, days, entries, enabledModules);
        var result = new List<FeatureValues>();

        foreach (var number in OwnNumbers.Where(n => enabledModules.Contains(n.Module!.Value)))
        {
            var values = new double?[days];
            foreach (var (index, payload) in byModule[number.Module!.Value])
            {
                values[index] = number.FromEntry!(payload);
            }

            Add(result, Feature(number), values);
        }

        var health = new HealthDay?[days];
        foreach (var day in healthDays)
        {
            var index = day.Day.DayNumber - first.DayNumber;
            if (index >= 0 && index < days)
            {
                health[index] = day;
            }
        }

        foreach (var number in HealthNumbers.Where(n => n.Module is { } m ? enabledModules.Contains(m) : heartEnabled))
        {
            var values = new double?[days];
            for (var i = 0; i < days; i++)
            {
                values[i] = health[i] is { } day ? number.FromHealth!(day) : null;
            }

            Add(result, Feature(number), values);
        }

        AddBinary(result, byModule, days, enabledModules);
        return result;
    }

    /// <summary>
    /// The features only the crash review shows: symptoms and pain are often early signs or
    /// consequences of a crash, so they are never hints. Keys: <c>symptoms.max</c>, <c>pain.max</c>, <c>pain.count</c>,
    /// then <c>symptoms.items:&lt;id&gt;</c> (catalog order, own tags after them by id). People log symptoms and pain
    /// when they have them, so a recorded day of an enabled module without such an entry counts as "none" (0); a day
    /// that is not recorded stays a gap.
    /// </summary>
    /// <param name="recorded">Recorded days of the range, index 0 = <paramref name="first"/>.</param>
    public static IReadOnlyList<FeatureValues> ExtractReview(DateOnly first, int days, IReadOnlyList<Entry> entries,
        IReadOnlySet<ModuleId> enabledModules, IReadOnlyList<bool> recorded)
    {
        var byModule = LatestPerDay(first, days, entries, enabledModules);
        var result = new List<FeatureValues>();
        var symptoms = enabledModules.Contains(ModuleId.Symptoms);
        var pain = enabledModules.Contains(ModuleId.Pain);

        double?[] NoneOnRecorded()
        {
            var values = new double?[days];
            for (var i = 0; i < days; i++)
            {
                values[i] = recorded[i] ? 0 : null;
            }

            return values;
        }

        if (symptoms)
        {
            var max = NoneOnRecorded();
            foreach (var (index, payload) in byModule[ModuleId.Symptoms])
            {
                max[index] = MaxIntensity(((SymptomsPayload)payload).Items?.Select(i => i.Intensity) ?? []);
            }

            Add(result, ReviewNumber(ModuleId.Symptoms, "max"), max);
        }

        if (pain)
        {
            var max = NoneOnRecorded();
            var count = NoneOnRecorded();
            foreach (var (index, payload) in byModule[ModuleId.Pain])
            {
                var regions = ((PainPayload)payload).Regions ?? [];
                max[index] = MaxIntensity(regions.Select(r => r.Intensity));
                count[index] = regions.Count;
            }

            Add(result, ReviewNumber(ModuleId.Pain, "max"), max);
            Add(result, ReviewNumber(ModuleId.Pain, "count"), count);
        }

        if (symptoms)
        {
            var perDay = byModule[ModuleId.Symptoms]
                .ToDictionary(e => e.Index, e => ((SymptomsPayload)e.Payload).Items?.Select(i => i.TagId).ToList() ?? []);
            var catalogIndex = ModuleCatalog.SymptomTags.Select((item, i) => (item.Id, i))
                .ToDictionary(x => x.Id, x => x.i, StringComparer.Ordinal);
            var ids = perDay.Values.SelectMany(t => t).Distinct(StringComparer.Ordinal)
                .OrderBy(id => catalogIndex.TryGetValue(id, out var i) ? i : int.MaxValue)
                .ThenBy(id => id, StringComparer.Ordinal);
            foreach (var id in ids)
            {
                var values = NoneOnRecorded();
                foreach (var (index, chosen) in perDay)
                {
                    values[index] = chosen.Contains(id, StringComparer.Ordinal) ? 1 : 0;
                }

                Add(result, Binary(ModuleId.Symptoms, "items", id), values);
            }
        }

        return result;
    }

    /// <summary>The strongest intensity of the day; an entry without any intensity (only kinds) is a gap.</summary>
    private static double? MaxIntensity(IEnumerable<int?> intensities) => intensities.Max();

    private static AnalysisFeature ReviewNumber(ModuleId module, string field)
    {
        var key = $"{module.ToKey()}.{field}";
        return new AnalysisFeature(key, module, FeatureOrigin.Entry, field, null, Continuous: true, key, Lead: false);
    }

    /// <summary>Every number key the analysis can extract, own first, then Health Connect (for rule tables).</summary>
    public static IReadOnlyList<string> NumberKeys { get; } = OwnNumbers.Concat(HealthNumbers).Select(n => n.Key).ToList();

    /// <summary>The number keys only the crash review extracts.</summary>
    public static IReadOnlyList<string> ReviewNumberKeys { get; } = ["symptoms.max", "pain.max", "pain.count"];

    /// <summary>The lead number keys, own first in catalog order, then Health Connect in fixed order.</summary>
    public static IReadOnlyList<string> LeadNumberKeys { get; } =
        OwnNumbers.Concat(HealthNumbers).Where(n => n.Lead).Select(n => n.Key).ToList();

    private static void AddBinary(List<FeatureValues> result, Dictionary<ModuleId, List<(int Index, ModulePayload Payload)>> byModule,
        int days, IReadOnlySet<ModuleId> enabled)
    {
        if (enabled.Contains(ModuleId.Movement))
        {
            // Activities are a Standard field: a day is known only if at least one activity was chosen.
            AddTags(result, byModule[ModuleId.Movement], days, ModuleId.Movement, "activities", ModuleCatalog.ActivityTags,
                p => ((MovementPayload)p).Activities?.Select(a => a.TagId).ToList(), knownWithoutTags: false);
        }

        if (enabled.Contains(ModuleId.Nutrition))
        {
            // The tags are the Minimal field: any entry of the day tells which were chosen.
            AddTags(result, byModule[ModuleId.Nutrition], days, ModuleId.Nutrition, "tags", ModuleCatalog.NutritionTags,
                p => ((NutritionPayload)p).Tags?.ToList(), knownWithoutTags: true);
        }

        if (enabled.Contains(ModuleId.Hydration))
        {
            AddToggle(result, byModule[ModuleId.Hydration], days, ModuleId.Hydration, "fluidSufficient", "no",
                p => ((HydrationPayload)p).FluidSufficient is { } b ? !b : null);
            AddToggle(result, byModule[ModuleId.Hydration], days, ModuleId.Hydration, "saltSufficient", "no",
                p => ((HydrationPayload)p).SaltSufficient is { } b ? !b : null);
        }

        if (enabled.Contains(ModuleId.Medication))
        {
            AddTags(result, byModule[ModuleId.Medication], days, ModuleId.Medication, "items", [],
                p => ((MedicationPayload)p).Items?.Select(i => i.TagId).ToList(), knownWithoutTags: true);
        }

        if (enabled.Contains(ModuleId.Cycle))
        {
            AddToggle(result, byModule[ModuleId.Cycle], days, ModuleId.Cycle, "menstruating", "yes",
                p => ((CyclePayload)p).Menstruating);
            foreach (var phase in ModuleCatalog.CyclePhases)
            {
                var values = new double?[days];
                foreach (var (index, payload) in byModule[ModuleId.Cycle])
                {
                    if (((CyclePayload)payload).Phase is { } chosen)
                    {
                        values[index] = chosen == phase.Id ? 1 : 0;
                    }
                }

                Add(result, Binary(ModuleId.Cycle, "phase", phase.Id), values);
            }
        }
    }

    private static void AddTags(List<FeatureValues> result, List<(int Index, ModulePayload Payload)> entries, int days,
        ModuleId module, string field, IReadOnlyList<CatalogItem> catalog, Func<ModulePayload, List<string>?> tags,
        bool knownWithoutTags)
    {
        var perDay = entries.Select(e => (e.Index, Tags: tags(e.Payload) ?? [])).ToList();
        var catalogIndex = catalog.Select((item, i) => (item.Id, i)).ToDictionary(x => x.Id, x => x.i, StringComparer.Ordinal);
        var ids = perDay.SelectMany(d => d.Tags).Distinct(StringComparer.Ordinal)
            .OrderBy(id => catalogIndex.TryGetValue(id, out var i) ? i : int.MaxValue)
            .ThenBy(id => id, StringComparer.Ordinal);

        foreach (var id in ids)
        {
            var values = new double?[days];
            foreach (var (index, chosen) in perDay)
            {
                if (chosen.Count > 0 || knownWithoutTags)
                {
                    values[index] = chosen.Contains(id, StringComparer.Ordinal) ? 1 : 0;
                }
            }

            Add(result, Binary(module, field, id), values);
        }
    }

    private static void AddToggle(List<FeatureValues> result, List<(int Index, ModulePayload Payload)> entries, int days,
        ModuleId module, string field, string answer, Func<ModulePayload, bool?> value)
    {
        var values = new double?[days];
        foreach (var (index, payload) in entries)
        {
            values[index] = value(payload) is { } b ? (b ? 1 : 0) : null;
        }

        Add(result, Binary(module, field, answer), values);
    }

    /// <summary>A feature without a single value is left out.</summary>
    private static void Add(List<FeatureValues> result, AnalysisFeature feature, double?[] values)
    {
        if (values.Any(v => v is not null))
        {
            result.Add(new FeatureValues(feature, values));
        }
    }

    /// <summary>The non-empty entries of enabled modules per module, one per day: the last saved one wins.</summary>
    internal static Dictionary<ModuleId, List<(int Index, ModulePayload Payload)>> LatestPerDay(DateOnly first, int days,
        IReadOnlyList<Entry> entries, IReadOnlySet<ModuleId> enabled)
    {
        var result = Enum.GetValues<ModuleId>().ToDictionary(m => m, _ => new List<(int, ModulePayload)>());
        var chosen = entries
            .Where(e => e.Module is not ModuleId.Crash and not ModuleId.Note && enabled.Contains(e.Module) && !e.Payload.IsEmpty())
            .Where(e => e.Day.DayNumber - first.DayNumber is var i && i >= 0 && i < days)
            .GroupBy(e => (e.Module, e.Day))
            .Select(g => g.Latest())
            .OrderBy(e => e.Day);
        foreach (var entry in chosen)
        {
            result[entry.Module].Add((entry.Day.DayNumber - first.DayNumber, entry.Payload));
        }

        return result;
    }

    private static int? MovementMinutes(MovementPayload p)
    {
        var minutes = p.Activities?.Where(a => a.DurationMinutes is not null).Select(a => a.DurationMinutes!.Value).ToList();
        return minutes is { Count: > 0 } ? minutes.Sum() : null;
    }

    private static Numeric Own(ModuleId module, string field, Func<ModulePayload, int?> value, bool lead = false,
        string? construct = null) =>
        new(module, field, FeatureOrigin.Entry, construct ?? module.ToKey() + "." + field, lead, FromEntry: p => value(p));

    private static Numeric Health(ModuleId? module, string field, Func<HealthDay, double?> value, string? construct = null,
        bool lead = false) =>
        new(module, field, FeatureOrigin.Health, construct ?? "hc." + field, lead, FromHealth: value);

    private static AnalysisFeature Feature(Numeric n) =>
        new(n.Key, n.Module, n.Origin, n.Field, null, Continuous: true, n.Construct, n.Lead);

    private static AnalysisFeature Binary(ModuleId module, string field, string option)
    {
        var key = $"{module.ToKey()}.{field}:{option}";
        return new AnalysisFeature(key, module, FeatureOrigin.Entry, field, option, Continuous: false, key, Lead: false);
    }
}
