using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Entries;

/// <summary>One payload per module with every field set to a valid value.</summary>
internal static class SamplePayloads
{
    public static readonly DateTimeOffset Morning = new(2026, 10, 1, 7, 30, 0, TimeSpan.Zero);

    public static IReadOnlyList<ModulePayload> All() =>
    [
        new EnergyPayload { Overall = 2, Energy = 3, Mood = 5 },
        new SleepPayload { Quality = 4, DurationMinutes = 7 * 60 + 15, Awakenings = 2 },
        new PainPayload
        {
            Regions =
            [
                new PainRegion { RegionId = "head", Intensity = Intensity.Moderate, Kinds = ["headache", "dull"] },
                new PainRegion { RegionId = "lowerBack", Intensity = 0 },
            ],
        },
        new SymptomsPayload
        {
            Items =
            [
                new SymptomItem { TagId = "fatigue", Intensity = Intensity.Severe },
                new SymptomItem { TagId = "c:0123456789abcdef0123456789abcdef", Intensity = 4 },
            ],
        },
        new StrainPayload { Overall = 6, Physical = 3, Cognitive = 8, Emotional = 0 },
        new MovementPayload
        {
            Rating = 3,
            Activities = [new ActivityItem { TagId = "walking", DurationMinutes = 20 }],
        },
        new NutritionPayload { Tags = ["coffee", "sugar"], MealCount = 3, LastMealUtc = Morning.AddHours(11) },
        new HydrationPayload { FluidSufficient = true, SaltSufficient = false, FluidMilliliters = 2500 },
        new MedicationPayload
        {
            Items = [new MedicationItem { TagId = "c:fedcba9876543210fedcba9876543210", DoseNote = "1 Tablette" }],
        },
        new CyclePayload { Menstruating = false, Phase = "luteal" },
        new CrashPayload
        {
            StartUtc = Morning, EndUtc = Morning.AddDays(2), Severity = 7, SuspectedTrigger = "Arzttermin, langer Weg",
        },
        new NotePayload { Text = "Ein ruhiger Tag. Ümlaute & \"Zeichen\" <ok>." },
    ];
}
