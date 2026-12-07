using Neapnote.Core.Modules;

namespace Neapnote.Core.Analysis;

/// <summary>
/// Which stored entries the analysis needs. The service loads only these, so notes and switched-off
/// modules are never decrypted; the engine gives the same result on them as on all entries.
/// </summary>
public static class AnalysisModules
{
    /// <summary>Crashes are read on any day and whether or not the module is on: recorded crashes keep counting.</summary>
    public const ModuleId Always = ModuleId.Crash;

    /// <summary>
    /// The enabled modules without crash and note, for the days of the range. Pain and symptoms give no features but
    /// make a day recorded, so they stay in.
    /// </summary>
    public static IReadOnlySet<ModuleId> ToLoad(IReadOnlySet<ModuleId> enabled) =>
        enabled.Where(m => m is not ModuleId.Crash and not ModuleId.Note).ToHashSet();
}
