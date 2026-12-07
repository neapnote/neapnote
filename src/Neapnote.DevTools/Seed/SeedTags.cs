using Neapnote.Core.Modules;

namespace Neapnote.DevTools.Seed;

/// <summary>A custom tag the seed needs. <see cref="Name"/> is its logical key; the real id is assigned when it is stored.</summary>
public sealed record SeedCustomTag(string Name, ModuleId Module, string FieldKey, bool Hidden);

public sealed record SeedHiddenCatalogTag(ModuleId Module, string FieldKey, string TagId);

/// <summary>
/// The own and hidden tags of the sample data. Hidden tags appear in older entries only, like tags a person
/// stopped using.
/// </summary>
public static class SeedTags
{
    public const string Tinnitus = "Tinnitus";
    public const string NightSweats = "Night sweats";
    public const string Yoga = "Yoga";
    public const string OatMilk = "Oat milk";
    public const string Magnesium = "Magnesium";
    public const string VitaminD = "Vitamin D";
    public const string Iron = "Iron";

    public static readonly IReadOnlyList<SeedCustomTag> Custom =
    [
        new(Tinnitus, ModuleId.Symptoms, "items", Hidden: false),
        new(NightSweats, ModuleId.Symptoms, "items", Hidden: true),
        new(Yoga, ModuleId.Movement, "activities", Hidden: false),
        new(OatMilk, ModuleId.Nutrition, "tags", Hidden: true),
        new(Magnesium, ModuleId.Medication, "items", Hidden: false),
        new(VitaminD, ModuleId.Medication, "items", Hidden: false),
        new(Iron, ModuleId.Medication, "items", Hidden: true),
    ];

    public static readonly IReadOnlyList<SeedHiddenCatalogTag> HiddenCatalog =
    [
        new(ModuleId.Symptoms, "items", "soreThroat"),
        new(ModuleId.Nutrition, "tags", "sugar"),
        new(ModuleId.Pain, "kinds", "tingling"),
    ];
}
