using Neapnote.Core.Entries;

namespace Neapnote.Core.Modules;

/// <summary>
/// The v1 modules, in their default order.
/// Label keys follow <c>Area_Element</c>: <c>Module_Sleep</c>, <c>Sleep_Quality</c>, <c>SymptomsTag_BrainFog</c>.
/// </summary>
public static class ModuleCatalog
{
    public static readonly IReadOnlyList<CatalogItem> SymptomTags = Items("SymptomsTag",
        "fatigue", "brainFog", "palpitations", "breathlessness", "dizziness", "sensorySensitivity",
        "fluLike", "soreThroat", "nausea");

    public static readonly IReadOnlyList<CatalogItem> PainKinds = Items("PainKind",
        "burning", "stabbing", "dull", "muscle", "joint", "headache", "tingling");

    public static readonly IReadOnlyList<CatalogItem> ActivityTags = Items("MovementTag",
        "walking", "cycling", "stretching", "physiotherapy", "household");

    public static readonly IReadOnlyList<CatalogItem> NutritionTags = Items("NutritionTag",
        "coffee", "alcohol", "histamineRich", "sugar");

    public static readonly IReadOnlyList<CatalogItem> CyclePhases = Items("CyclePhase",
        "menstrual", "follicular", "ovulation", "luteal");

    public static readonly IReadOnlyList<ModuleDefinition> All =
    [
        Module(ModuleId.Energy, typeof(EnergyPayload),
            Field(ModuleId.Energy, "overall", FieldType.EmojiScale, DetailLevel.Minimal) with { HasHelp = true },
            Field(ModuleId.Energy, "energy", FieldType.Scale, DetailLevel.Standard) with { HasHelp = true },
            Field(ModuleId.Energy, "mood", FieldType.Scale, DetailLevel.Standard) with { HasHelp = true }),

        Module(ModuleId.Sleep, typeof(SleepPayload),
            Field(ModuleId.Sleep, "quality", FieldType.EmojiScale, DetailLevel.Minimal),
            Field(ModuleId.Sleep, "durationMinutes", FieldType.Duration, DetailLevel.Standard,
                range: ValueRanges.DayMinutes),
            Field(ModuleId.Sleep, "awakenings", FieldType.Number, DetailLevel.Detailed,
                range: ValueRanges.Awakenings) with { HasHelp = true }),

        Module(ModuleId.Pain, typeof(PainPayload),
            Field(ModuleId.Pain, "regions", FieldType.BodyMap, DetailLevel.Minimal, subFields:
            [
                Field(ModuleId.Pain, "intensity", FieldType.Scale, DetailLevel.Minimal, range: Intensity.Range),
                Field(ModuleId.Pain, "kinds", FieldType.TagSet, DetailLevel.Standard, options: PainKinds),
            ])),

        Module(ModuleId.Symptoms, typeof(SymptomsPayload),
            Field(ModuleId.Symptoms, "items", FieldType.TagSet, DetailLevel.Minimal, options: SymptomTags, subFields:
            [
                Field(ModuleId.Symptoms, "intensity", FieldType.Scale, DetailLevel.Minimal, range: Intensity.Range),
            ])),

        Module(ModuleId.Strain, typeof(StrainPayload),
            Field(ModuleId.Strain, "overall", FieldType.Scale, DetailLevel.Minimal),
            Field(ModuleId.Strain, "physical", FieldType.Scale, DetailLevel.Standard) with { HasHelp = true },
            Field(ModuleId.Strain, "cognitive", FieldType.Scale, DetailLevel.Standard) with { HasHelp = true },
            Field(ModuleId.Strain, "emotional", FieldType.Scale, DetailLevel.Standard) with { HasHelp = true }),

        Module(ModuleId.Movement, typeof(MovementPayload),
            Field(ModuleId.Movement, "rating", FieldType.EmojiScale, DetailLevel.Minimal) with { HasHelp = true },
            Field(ModuleId.Movement, "activities", FieldType.TagSet, DetailLevel.Standard, options: ActivityTags,
                subFields:
                [
                    Field(ModuleId.Movement, "durationMinutes", FieldType.Duration, DetailLevel.Standard,
                        range: ValueRanges.DayMinutes),
                ])),

        Module(ModuleId.Nutrition, typeof(NutritionPayload),
            Field(ModuleId.Nutrition, "tags", FieldType.TagSet, DetailLevel.Minimal, options: NutritionTags),
            Field(ModuleId.Nutrition, "mealCount", FieldType.Number, DetailLevel.Standard,
                range: ValueRanges.MealCount) with { HasHelp = true },
            Field(ModuleId.Nutrition, "lastMealUtc", FieldType.Timestamp, DetailLevel.Detailed)),

        Module(ModuleId.Hydration, typeof(HydrationPayload),
            Field(ModuleId.Hydration, "fluidSufficient", FieldType.Toggle, DetailLevel.Minimal) with { HasHelp = true },
            Field(ModuleId.Hydration, "saltSufficient", FieldType.Toggle, DetailLevel.Minimal) with { HasHelp = true },
            Field(ModuleId.Hydration, "fluidMilliliters", FieldType.Number, DetailLevel.Standard,
                range: ValueRanges.FluidMilliliters)) with { PayloadVersion = 2 },

        Module(ModuleId.Medication, typeof(MedicationPayload),
            Field(ModuleId.Medication, "items", FieldType.TagSet, DetailLevel.Minimal, subFields:
            [
                Field(ModuleId.Medication, "doseNote", FieldType.Text, DetailLevel.Standard,
                    maxLength: TextLimits.DoseNote),
            ])),

        Module(ModuleId.Cycle, typeof(CyclePayload),
            Field(ModuleId.Cycle, "menstruating", FieldType.Toggle, DetailLevel.Minimal),
            Field(ModuleId.Cycle, "phase", FieldType.Choice, DetailLevel.Standard, options: CyclePhases)),

        Module(ModuleId.Crash, typeof(CrashPayload), Cardinality.Many, usesDetailLevels: false,
            Field(ModuleId.Crash, "startUtc", FieldType.Timestamp, DetailLevel.Minimal),
            Field(ModuleId.Crash, "endUtc", FieldType.Timestamp, DetailLevel.Minimal),
            Field(ModuleId.Crash, "severity", FieldType.Scale, DetailLevel.Minimal),
            Field(ModuleId.Crash, "suspectedTrigger", FieldType.Text, DetailLevel.Minimal,
                maxLength: TextLimits.Short)),

        Module(ModuleId.Note, typeof(NotePayload), Cardinality.OnePerDay, usesDetailLevels: false,
            Field(ModuleId.Note, "text", FieldType.Text, DetailLevel.Minimal, maxLength: TextLimits.Note)) with { SupportsCopy = false },
    ];

    /// <summary>
    /// The minimal set for a useful analysis, in the order shown on Today and in onboarding:
    /// the crash as the outcome plus three one-tap day features (energy, sleep, strain).
    /// </summary>
    public static readonly IReadOnlyList<ModuleId> Suggested =
        [ModuleId.Energy, ModuleId.Sleep, ModuleId.Strain, ModuleId.Crash];

    /// <summary>Modules enabled on first start (onboarding suggestion).</summary>
    public static readonly IReadOnlySet<ModuleId> EnabledByDefault = new HashSet<ModuleId>(Suggested);

    public static ModuleDefinition Get(ModuleId id) =>
        All.FirstOrDefault(m => m.Id == id) ?? throw new ArgumentOutOfRangeException(nameof(id));

    private static ModuleDefinition Module(ModuleId id, Type payloadType, params FieldDefinition[] fields) =>
        Module(id, payloadType, Cardinality.OnePerDay, usesDetailLevels: true, fields);

    private static ModuleDefinition Module(ModuleId id, Type payloadType, Cardinality cardinality,
        bool usesDetailLevels, params FieldDefinition[] fields) =>
        new(id, payloadType, PayloadVersion: 1, cardinality, usesDetailLevels, fields);

    private static FieldDefinition Field(ModuleId module, string key, FieldType type, DetailLevel minLevel,
        ValueRange? range = null, int? maxLength = null, IReadOnlyList<CatalogItem>? options = null,
        IReadOnlyList<FieldDefinition>? subFields = null) =>
        new(key, type, minLevel, $"{module}_{Pascal(key)}", range ?? DefaultRange(type), maxLength,
            options ?? [], subFields ?? []);

    private static ValueRange? DefaultRange(FieldType type) => type switch
    {
        FieldType.Scale => ValueRanges.Scale,
        FieldType.EmojiScale => ValueRanges.EmojiScale,
        _ => null,
    };

    private static CatalogItem[] Items(string area, params string[] ids) =>
        ids.Select(id => new CatalogItem(id, $"{area}_{Pascal(id)}")).ToArray();

    private static string Pascal(string camel) => char.ToUpperInvariant(camel[0]) + camel[1..];
}
