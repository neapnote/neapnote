using Neapnote.Core.Analysis;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Analysis;

public class AnalysisModulesTests
{
    [Fact]
    public void ToLoad_keeps_enabled_modules_without_crash_and_note()
    {
        var all = Enum.GetValues<ModuleId>().ToHashSet();

        var load = AnalysisModules.ToLoad(all);

        Assert.Equal(all.Except([ModuleId.Crash, ModuleId.Note]).Order(), load.Order());
        Assert.Contains(ModuleId.Pain, load);
        Assert.Contains(ModuleId.Symptoms, load);
    }

    [Fact]
    public void ToLoad_leaves_out_switched_off_modules()
    {
        var load = AnalysisModules.ToLoad(new HashSet<ModuleId> { ModuleId.Sleep, ModuleId.Note });

        Assert.Equal([ModuleId.Sleep], load);
    }

    [Fact]
    public void Crashes_are_always_loaded() => Assert.Equal(ModuleId.Crash, AnalysisModules.Always);
}
