using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.CheckIn;

/// <summary>
/// Whether the basics of a day are recorded. Only modules with a question that always has an answer count: an empty
/// pain, symptom, nutrition or medication card may just mean "nothing of that today", and notes and crashes are
/// optional by nature. Details beyond the basics never matter.
/// </summary>
public static class DayCompletion
{
    /// <summary>Remembered days; older ones drop out, the list must not grow for ever.</summary>
    public const int MaxRememberedDays = 400;

    public static bool Counts(ModuleId module) => module is
        ModuleId.Energy or ModuleId.Sleep or ModuleId.Strain or ModuleId.Movement or ModuleId.Hydration or ModuleId.Cycle;

    /// <summary>True when at least one enabled module counts and all that do have their basics.</summary>
    public static bool IsComplete(IEnumerable<ModuleId> enabled, IReadOnlyDictionary<ModuleId, ModulePayload> payloads)
    {
        var counted = enabled.Where(Counts).ToList();
        return counted.Count > 0 && counted.All(m => payloads.TryGetValue(m, out var payload) && HasBasics(payload));
    }

    /// <summary>The list with the day added, newest last and limited to <see cref="MaxRememberedDays"/>.</summary>
    public static IReadOnlyList<DateOnly> Remember(IReadOnlyList<DateOnly> days, DateOnly day) =>
        [.. days.Append(day).Distinct().Order().TakeLast(MaxRememberedDays)];

    private static bool HasBasics(ModulePayload payload) => payload switch
    {
        EnergyPayload energy => energy.Overall is not null,
        SleepPayload sleep => sleep.Quality is not null,
        StrainPayload strain => strain.Overall is not null,

        // How it felt, or what and how long: one of the two is enough.
        MovementPayload movement => !movement.IsEmpty(),
        HydrationPayload hydration => hydration.FluidSufficient is not null && hydration.SaltSufficient is not null,
        CyclePayload cycle => cycle.Menstruating is not null,
        _ => false,
    };
}
