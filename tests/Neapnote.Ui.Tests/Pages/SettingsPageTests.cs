using Bunit;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

public class SettingsPageTests : UiTestContext
{
    [Fact]
    public async Task Move_buttons_only_show_in_reorder_mode_and_reorder_modules()
    {
        await Settings.EnsureLoadedAsync();
        var cut = Render<ModulesSettingsPage>();
        Assert.Empty(cut.FindAll(".icon-button"));

        cut.Find(".group-header button").Click();
        cut.FindAll(".module-list li").Single(r => r.TextContent.Contains("Sleep"))
            .QuerySelector("[aria-label='Move Sleep up']")!.Click();

        Assert.Equal([ModuleId.Sleep, ModuleId.Energy], Settings.Current.Modules.Take(2).Select(m => m.Module));

        cut.Find(".group-header button").Click();
        Assert.Empty(cut.FindAll(".icon-button"));
    }

    [Fact]
    public async Task The_default_order_button_only_shows_while_reordering_and_is_off_for_the_default()
    {
        await Settings.EnsureLoadedAsync();
        var cut = Render<ModulesSettingsPage>();
        Assert.Empty(cut.FindAll(".order-reset"));

        cut.Find(".group-header button").Click();

        Assert.True(cut.Find(".order-reset button").HasAttribute("disabled"));
    }

    [Fact]
    public async Task The_default_order_button_restores_the_order_and_keeps_the_switches()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.Move(
            Settings.Current.Modules.Select(m => m.Module == ModuleId.Pain ? m with { Enabled = true } : m), ModuleId.Crash, -3));
        var cut = Render<ModulesSettingsPage>();
        cut.Find(".group-header button").Click();
        Assert.False(cut.Find(".order-reset button").HasAttribute("disabled"));

        cut.Find(".order-reset button").Click();

        Assert.True(ModuleSettings.IsDefaultOrder(Settings.Current.Modules));
        Assert.True(Settings.Current.Modules.Single(m => m.Module == ModuleId.Pain).Enabled);
        Assert.True(cut.Find(".order-reset button").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Detail_levels_follow_the_switch()
    {
        await Settings.EnsureLoadedAsync();
        var cut = Render<ModulesSettingsPage>();
        var painRow = () => cut.FindAll(".module-list li").Single(r => r.TextContent.Contains("Pain"));
        Assert.Empty(painRow().QuerySelectorAll("[role=radio]"));

        painRow().QuerySelector("input")!.Change(true);

        Assert.Equal(2, painRow().QuerySelectorAll("[role=radio]").Length);
    }

    [Fact]
    public async Task Only_levels_that_differ_are_offered()
    {
        await Settings.EnsureLoadedAsync();
        var cut = Render<ModulesSettingsPage>();
        var row = (string name) => cut.FindAll(".module-list li").Single(r => r.TextContent.Contains(name));

        Assert.Equal(2, row("Well-being").QuerySelectorAll("[role=radio]").Length);
        Assert.Equal(3, row("Sleep").QuerySelectorAll("[role=radio]").Length);
    }

    [Fact]
    public async Task Choosing_a_font_on_the_advanced_page_stores_it()
    {
        var cut = Render<AdvancedSettingsPage>();

        cut.FindAll("[role=radio]").Single(r => r.TextContent.Contains("Figtree")).Click();

        Assert.Equal(FontChoice.Figtree, Settings.Current.Preferences.Font);
        await Settings.EnsureLoadedAsync();
        Assert.Equal("true", cut.FindAll("[role=radio]").Single(r => r.TextContent.Contains("Figtree")).GetAttribute("aria-checked"));
    }

    [Fact]
    public async Task Choosing_a_wallpaper_on_the_advanced_page_stores_it_and_marks_it()
    {
        await Settings.EnsureLoadedAsync();
        var cut = Render<AdvancedSettingsPage>();
        var rows = () => cut.FindAll("[role=radiogroup]")[1].QuerySelectorAll("[role=radio]");
        Assert.Equal(4, rows().Length);
        Assert.Equal("true", rows()[0].GetAttribute("aria-checked"));

        rows().Single(r => r.TextContent.Contains("Mist")).Click();

        Assert.Equal(WallpaperChoice.Mist, Settings.Current.Preferences.Wallpaper);
        Assert.Equal("true", rows().Single(r => r.TextContent.Contains("Mist")).GetAttribute("aria-checked"));
        Assert.Equal("false", rows()[0].GetAttribute("aria-checked"));
    }

    [Fact]
    public async Task The_theme_host_passes_the_wallpaper_to_the_page()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Wallpaper = WallpaperChoice.Dawn });
        var module = JSInterop.SetupModule("./_content/Neapnote.Ui/js/shell.js");
        module.Mode = Bunit.JSRuntimeMode.Loose;

        Render<Neapnote.Ui.Layout.ThemeHost>();

        var call = Assert.Single(module.Invocations, i => i.Identifier == "apply");
        Assert.Equal("dawn", call.Arguments[4]);
    }
}
