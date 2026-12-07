using Neapnote.Core.Modules;

namespace Neapnote.Core.CheckIn;

/// <summary>The modules the Today screen can show as cards. The crash card has its own flow (CrashService), not the autosave of the others.</summary>
public static class CheckInModules
{
    private static readonly HashSet<ModuleId> Supported =
        [
            ModuleId.Energy, ModuleId.Sleep, ModuleId.Pain, ModuleId.Symptoms, ModuleId.Strain,
            ModuleId.Movement, ModuleId.Nutrition, ModuleId.Hydration, ModuleId.Medication, ModuleId.Cycle,
            ModuleId.Note, ModuleId.Crash,
        ];

    public static bool IsSupported(ModuleId module) => Supported.Contains(module);
}
