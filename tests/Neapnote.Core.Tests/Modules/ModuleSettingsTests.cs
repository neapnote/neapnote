using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Modules;

public class ModuleSettingsTests
{
    [Fact]
    public void Defaults_cover_all_modules_with_the_suggestion_first_then_catalog_order()
    {
        var defaults = ModuleSettings.CreateDefaults();

        Assert.Equal(
            ModuleCatalog.Suggested.Concat(ModuleCatalog.All.Select(m => m.Id).Except(ModuleCatalog.Suggested)),
            defaults.Select(s => s.Module));
        Assert.Equal(Enumerable.Range(0, defaults.Count), defaults.Select(s => s.Order));
    }

    [Fact]
    public void Defaults_enable_energy_sleep_strain_and_crash_in_that_order_at_minimal()
    {
        var defaults = ModuleSettings.CreateDefaults();

        Assert.Equal(
            [ModuleId.Energy, ModuleId.Sleep, ModuleId.Strain, ModuleId.Crash],
            defaults.Where(s => s.Enabled).Select(s => s.Module));
        Assert.All(defaults, s => Assert.Equal(DetailLevel.Minimal, s.DetailLevel));
    }

    [Fact]
    public void Suggestion_is_the_crash_outcome_plus_one_tap_day_features()
    {
        Assert.Equal([ModuleId.Energy, ModuleId.Sleep, ModuleId.Strain, ModuleId.Crash], ModuleCatalog.Suggested);
        Assert.Equal(ModuleCatalog.Suggested.ToHashSet(), ModuleCatalog.EnabledByDefault);
    }

    [Fact]
    public void Normalize_dedupes_fills_gaps_and_renumbers()
    {
        var input = new[]
        {
            new ModuleSettings(ModuleId.Sleep, true, 7, DetailLevel.Standard),
            new ModuleSettings(ModuleId.Sleep, false, 8, DetailLevel.Minimal),
            new ModuleSettings(ModuleId.Energy, true, 2, DetailLevel.Minimal),
        };

        var result = ModuleSettings.Normalize(input);

        Assert.Equal(ModuleCatalog.All.Count, result.Count);
        Assert.Equal([ModuleId.Energy, ModuleId.Sleep], result.Take(2).Select(m => m.Module));
        Assert.Equal(DetailLevel.Standard, result[1].DetailLevel);
        Assert.Equal(Enumerable.Range(0, result.Count), result.Select(m => m.Order));
    }

    [Fact]
    public void Move_swaps_neighbours_and_keeps_orders_gap_free()
    {
        var result = ModuleSettings.Move(ModuleSettings.CreateDefaults(), ModuleId.Sleep, -1);

        Assert.Equal([ModuleId.Sleep, ModuleId.Energy], result.Take(2).Select(m => m.Module));
        Assert.Equal(Enumerable.Range(0, result.Count), result.Select(m => m.Order));
    }

    [Fact]
    public void Move_stops_at_both_ends()
    {
        var defaults = ModuleSettings.CreateDefaults();

        Assert.Equal(defaults, ModuleSettings.Move(defaults, ModuleId.Energy, -1));
        Assert.Equal(defaults, ModuleSettings.Move(defaults, ModuleId.Note, 1));
    }

    [Fact]
    public void Move_keeps_enabled_flag_and_detail_level()
    {
        var input = ModuleSettings.CreateDefaults()
            .Select(m => m.Module == ModuleId.Sleep ? m with { Enabled = true, DetailLevel = DetailLevel.Detailed } : m)
            .ToList();

        var result = ModuleSettings.Move(input, ModuleId.Sleep, 3);

        var pain = Assert.Single(result, m => m.Module == ModuleId.Sleep);
        Assert.Equal(4, pain.Order);
        Assert.True(pain.Enabled);
        Assert.Equal(DetailLevel.Detailed, pain.DetailLevel);
    }

    [Fact]
    public void Normalize_lowers_levels_the_module_does_not_offer()
    {
        var input = ModuleSettings.CreateDefaults()
            .Select(m => m with { DetailLevel = DetailLevel.Detailed })
            .ToList();

        var result = ModuleSettings.Normalize(input).ToDictionary(m => m.Module);

        Assert.Equal(DetailLevel.Detailed, result[ModuleId.Sleep].DetailLevel);
        Assert.Equal(DetailLevel.Detailed, result[ModuleId.Nutrition].DetailLevel);
        Assert.Equal(DetailLevel.Standard, result[ModuleId.Energy].DetailLevel);
        Assert.Equal(DetailLevel.Standard, result[ModuleId.Symptoms].DetailLevel);
        Assert.Equal(DetailLevel.Minimal, result[ModuleId.Crash].DetailLevel);
        Assert.Equal(DetailLevel.Minimal, result[ModuleId.Note].DetailLevel);
    }

    [Fact]
    public void Defaults_are_recognised_as_the_default_order()
    {
        Assert.True(ModuleSettings.IsDefaultOrder(ModuleSettings.CreateDefaults()));
        Assert.False(ModuleSettings.IsDefaultOrder(ModuleSettings.Move(ModuleSettings.CreateDefaults(), ModuleId.Crash, -1)));
    }

    [Fact]
    public void Resetting_the_order_keeps_switches_levels_and_hidden_tags()
    {
        var custom = ModuleSettings.CreateDefaults()
            .Select(m => m.Module == ModuleId.Sleep ? m with { Enabled = false, DetailLevel = DetailLevel.Detailed } : m)
            .ToList();
        var moved = ModuleSettings.Move(ModuleSettings.Move(custom, ModuleId.Crash, -3), ModuleId.Pain, -5);

        var reset = ModuleSettings.ResetOrder(moved);

        Assert.True(ModuleSettings.IsDefaultOrder(reset));
        Assert.Equal(Enumerable.Range(0, reset.Count), reset.Select(m => m.Order));
        var sleep = reset.Single(m => m.Module == ModuleId.Sleep);
        Assert.False(sleep.Enabled);
        Assert.Equal(DetailLevel.Detailed, sleep.DetailLevel);
    }
}
