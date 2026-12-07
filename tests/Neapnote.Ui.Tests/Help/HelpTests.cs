using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Modules;
using Neapnote.Ui.Help;
using Neapnote.Ui.Layout;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Help;

public class HelpTests : UiTestContext
{
    private const string Module = "./_content/Neapnote.Ui/js/help.js";

    private HelpResolver Resolver => Services.GetRequiredService<HelpResolver>();

    private async Task<string> AddTagAsync(string label, string? description)
    {
        await Settings.EnsureLoadedAsync();
        var result = await Settings.AddCustomTagAsync(ModuleId.Symptoms, "items", label, [], description);
        return result.Tag!.Id;
    }

    [Fact]
    public void A_module_key_resolves_to_the_module_name_and_text()
    {
        var content = Resolver.Resolve("ModuleHelp_Sleep");

        Assert.Equal("Sleep", content!.Title);
        Assert.Equal("How well you slept in the night that ends today.", content.Body);
    }

    [Theory]
    [InlineData("HistoryHelp_Calendar", "Calendar", "Nothing is calculated")]
    [InlineData("HistoryHelp_NoValue", "No value", "dashed frame")]
    [InlineData("HistoryHelp_CrashBar", "Crash bar", "marks a crash")]
    public void The_history_legend_keys_resolve_to_a_title_and_text(string key, string title, string part)
    {
        var content = Resolver.Resolve(key);

        Assert.Equal(title, content!.Title);
        Assert.Contains(part, content.Body);
    }

    [Fact]
    public void A_catalog_tag_key_resolves_to_the_tag_label()
    {
        var content = Resolver.Resolve("SymptomsTagHelp_BrainFog");

        Assert.Equal("Brain fog", content!.Title);
        Assert.StartsWith("Trouble thinking clearly", content.Body);
    }

    [Fact]
    public async Task A_custom_tag_shows_its_own_description_only_when_it_has_one()
    {
        var with = await AddTagAsync("Tinnitus", "A ringing in the ears.");
        var without = await AddTagAsync("Kribbeln", null);

        Assert.Equal(new HelpContent("Tinnitus", "A ringing in the ears."), Resolver.Resolve(with));
        Assert.Null(Resolver.Resolve(without));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ModuleHelp_Unknown")]
    [InlineData("Module_Sleep")]
    [InlineData("c:0123456789abcdef0123456789abcdef")]
    public void Anything_else_resolves_to_nothing(string? target)
    {
        Assert.Null(Resolver.Resolve(target));
    }

    [Fact]
    public async Task The_resolver_follows_the_language()
    {
        await Settings.UpdatePreferencesAsync(p => p with { Culture = "de" });

        var content = Resolver.Resolve("ModuleHelp_Sleep");

        Assert.Equal("Schlaf", content!.Title);
        Assert.StartsWith("Wie gut du", content.Body);
    }

    [Fact]
    public async Task A_long_press_opens_the_sheet_and_retires_the_tip()
    {
        await Settings.EnsureLoadedAsync();
        var module = JSInterop.SetupModule(Module);
        module.Mode = JSRuntimeMode.Loose;
        var cut = Render<HelpHost>();
        Assert.Single(module.Invocations, i => i.Identifier == "attach");
        Assert.Empty(cut.FindAll(".sheet__body"));

        await cut.InvokeAsync(() => cut.Instance.OnLongPress("ModuleHelp_Energy"));

        Assert.Equal("Well-being", cut.Find(".sheet__body h2").TextContent);
        Assert.Contains("How you are today", cut.Find(".sheet__body p").TextContent);
        Assert.Single(module.Invocations, i => i.Identifier == "open");
        Assert.True(Settings.Current.Preferences.HelpTipDismissed);
    }

    [Fact]
    public async Task A_long_press_on_a_field_label_explains_the_field_under_its_own_name()
    {
        await Settings.EnsureLoadedAsync();
        var module = JSInterop.SetupModule(Module);
        module.Mode = JSRuntimeMode.Loose;
        var cut = Render<HelpHost>();

        await cut.InvokeAsync(() => cut.Instance.OnLongPress("EnergyHelp_Mood"));

        Assert.Equal("Mood", cut.Find(".sheet__body h2").TextContent);
        Assert.Contains("regardless of how much energy", cut.Find(".sheet__body p").TextContent);
    }

    [Fact]
    public async Task A_long_press_on_something_without_text_does_nothing()
    {
        await Settings.EnsureLoadedAsync();
        var module = JSInterop.SetupModule(Module);
        module.Mode = JSRuntimeMode.Loose;
        var cut = Render<HelpHost>();

        await cut.InvokeAsync(() => cut.Instance.OnLongPress("ModuleHelp_Unknown"));

        Assert.Empty(cut.FindAll(".sheet__body"));
        Assert.DoesNotContain(module.Invocations, i => i.Identifier == "open");
        Assert.False(Settings.Current.Preferences.HelpTipDismissed);
    }

    [Fact]
    public async Task The_sheet_closes_with_the_button_and_when_the_dialog_closes_itself()
    {
        await Settings.EnsureLoadedAsync();
        var module = JSInterop.SetupModule(Module);
        module.Mode = JSRuntimeMode.Loose;
        var cut = Render<HelpHost>();
        await cut.InvokeAsync(() => cut.Instance.OnLongPress("ModuleHelp_Energy"));

        cut.Find(".sheet__body button").Click();

        Assert.Empty(cut.FindAll(".sheet__body"));
        Assert.Single(module.Invocations, i => i.Identifier == "close");

        await cut.InvokeAsync(() => cut.Instance.OnLongPress("ModuleHelp_Sleep"));
        cut.Find("dialog").TriggerEvent("onclose", EventArgs.Empty);

        Assert.Empty(cut.FindAll(".sheet__body"));
    }

    [Fact]
    public async Task Card_titles_and_tags_carry_the_help_target()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = m.Module is ModuleId.Energy or ModuleId.Symptoms })
            .ToList());
        var described = await AddTagAsync("Tinnitus", "A ringing in the ears.");
        await AddTagAsync("Kribbeln", null);
        var cut = Render<Home>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section.card")));

        Assert.Equal(
            ["ModuleHelp_Energy", "ModuleHelp_Symptoms"],
            cut.FindAll(".card__title").Select(t => t.GetAttribute("data-help")));
        cut.Find(".tag-picker__more").Click();
        var chips = cut.FindAll(".tag-chip");
        Assert.Equal("SymptomsTagHelp_Fatigue", chips.Single(c => c.TextContent == "Fatigue").GetAttribute("data-help"));
        Assert.Equal(described, chips.Single(c => c.TextContent == "Tinnitus").GetAttribute("data-help"));
        Assert.Null(chips.Single(c => c.TextContent == "Kribbeln").GetAttribute("data-help"));
    }

    [Fact]
    public async Task Module_names_in_the_settings_carry_the_help_target()
    {
        await Settings.EnsureLoadedAsync();
        var cut = Render<ModulesSettingsPage>();

        var energy = cut.FindAll(".module-list [data-help]").Single(e => e.TextContent == "Well-being");

        Assert.Equal("ModuleHelp_Energy", energy.GetAttribute("data-help"));
    }
}
