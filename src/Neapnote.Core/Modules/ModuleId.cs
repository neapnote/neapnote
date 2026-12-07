namespace Neapnote.Core.Modules;

/// <summary>
/// The trackable areas of v1. The enum name is used for resource keys; the persisted form is
/// <see cref="ModuleKeys.ToKey"/> and must never change.
/// </summary>
public enum ModuleId
{
    Energy,
    Sleep,
    Pain,
    Symptoms,
    Strain,
    Movement,
    Nutrition,
    Hydration,
    Medication,
    Cycle,
    Crash,
    Note,
}

public static class ModuleKeys
{
    /// <summary>The stable key stored in <c>entries.module</c>.</summary>
    public static string ToKey(this ModuleId module) => module switch
    {
        ModuleId.Energy => "energy",
        ModuleId.Sleep => "sleep",
        ModuleId.Pain => "pain",
        ModuleId.Symptoms => "symptoms",
        ModuleId.Strain => "strain",
        ModuleId.Movement => "movement",
        ModuleId.Nutrition => "nutrition",
        ModuleId.Hydration => "hydration",
        ModuleId.Medication => "medication",
        ModuleId.Cycle => "cycle",
        ModuleId.Crash => "crash",
        ModuleId.Note => "note",
        _ => throw new ArgumentOutOfRangeException(nameof(module)),
    };

    public static bool TryParse(string key, out ModuleId module)
    {
        foreach (var candidate in Enum.GetValues<ModuleId>())
        {
            if (string.Equals(candidate.ToKey(), key, StringComparison.Ordinal))
            {
                module = candidate;
                return true;
            }
        }

        module = default;
        return false;
    }
}
