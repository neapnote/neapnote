using Bunit;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

public class ExplanationsPageTests : UiTestContext
{
    [Fact]
    public async Task Lists_the_available_modules_with_their_tags()
    {
        await Settings.EnsureLoadedAsync();

        var cut = Render<ExplanationsPage>();

        Assert.Equal(
            ["Well-being", "Sleep", "Pain", "Symptoms", "Exertion", "Movement", "Food", "Fluids & salt", "Medication & supplements", "Cycle", "Crash", "Note", "History: Calendar"],
            cut.FindAll(".explanation h2").Select(h => h.TextContent));
        var symptoms = cut.FindAll(".explanation").Single(s => s.QuerySelector("h2")!.TextContent == "Symptoms");
        Assert.Equal(9, symptoms.QuerySelectorAll("dt").Length);
        Assert.Contains("Brain fog", symptoms.QuerySelectorAll("dt").Select(d => d.TextContent));
        Assert.Contains("Trouble thinking clearly", symptoms.TextContent);
    }

    [Fact]
    public async Task Well_being_explains_its_three_fields()
    {
        await Settings.EnsureLoadedAsync();

        var cut = Render<ExplanationsPage>();

        var section = cut.FindAll(".explanation").Single(s => s.QuerySelector("h2")!.TextContent == "Well-being");
        Assert.Equal(["Overall", "Energy", "Mood"], section.QuerySelectorAll("dt").Select(d => d.TextContent));
        Assert.Contains("energy reserve", section.QuerySelectorAll("dd")[1].TextContent);
    }

    [Fact]
    public async Task The_history_explains_the_heart_card()
    {
        await Settings.EnsureLoadedAsync();

        var cut = Render<ExplanationsPage>();

        var section = cut.FindAll(".explanation").Single(s => s.QuerySelector("h2")!.TextContent == "History: Calendar");
        var heart = section.QuerySelectorAll("dt").Single(d => d.TextContent == "Heart");
        Assert.Contains("Health Connect", heart.NextElementSibling!.TextContent);
    }

    [Fact]
    public async Task Own_tags_appear_only_with_a_description()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.AddCustomTagAsync(ModuleId.Symptoms, "items", "Tinnitus", [], "A ringing in the ears.");
        await Settings.AddCustomTagAsync(ModuleId.Symptoms, "items", "Kribbeln", []);

        var cut = Render<ExplanationsPage>();

        Assert.Contains("Tinnitus", cut.Markup);
        Assert.Contains("A ringing in the ears.", cut.Markup);
        Assert.DoesNotContain("Kribbeln", cut.Markup);
    }

    [Fact]
    public async Task The_settings_link_to_the_page()
    {
        await Settings.EnsureLoadedAsync();

        var cut = Render<SettingsPage>();

        Assert.Contains(cut.FindAll("a.list-row"), a => a.GetAttribute("href") == "settings/explanations");
    }

    [Fact]
    public async Task The_chosen_level_says_what_it_adds()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = m.Module is ModuleId.Sleep or ModuleId.Symptoms or ModuleId.Energy })
            .ToList());
        var cut = Render<ModulesSettingsPage>();
        var row = (string name) => cut.FindAll(".module-list li").Single(r => r.TextContent.Contains(name));
        var hint = (string name) => row(name).QuerySelector(".level-hint")?.TextContent;

        Assert.Null(hint("Sleep"));

        row("Sleep").QuerySelectorAll("[role=radio]")[1].Click();
        Assert.Equal("Also includes: Sleep duration", hint("Sleep"));

        row("Sleep").QuerySelectorAll("[role=radio]")[2].Click();
        Assert.Equal("Also includes: Times woken up", hint("Sleep"));

        row("Symptoms").QuerySelectorAll("[role=radio]")[1].Click();
        Assert.Equal("Also includes: intensity as a slider", hint("Symptoms"));
    }

    [Fact]
    public void The_page_explains_the_history_calendar()
    {
        var cut = Render<ExplanationsPage>();

        var section = cut.Find("section[aria-labelledby=exp-history]");
        Assert.Contains("Nothing is calculated", section.TextContent);
        Assert.Contains("Crash bar", section.TextContent);
    }

    [Fact]
    public async Task Ends_with_the_way_to_how_the_analysis_works()
    {
        await Settings.EnsureLoadedAsync();

        var link = Render<ExplanationsPage>().Find("a.list-row");

        Assert.Equal("analysis/method?from=explanations", link.GetAttribute("href"));
        Assert.Equal("How the analysis works", link.TextContent.Trim());
    }
}
