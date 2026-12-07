using Bunit;
using Neapnote.Ui.Components;

namespace Neapnote.Ui.Tests.Components;

/// <summary>The language choice in the settings and the onboarding (AppearanceSettings).</summary>
public class LanguageChoiceTests : UiTestContext
{
    [Fact]
    public void Main_languages_come_first_the_machine_translated_ones_in_an_open_group_below()
    {
        var cut = Render<AppearanceSettings>();

        var group = cut.Find("[role=radiogroup][aria-labelledby=lang-label]");
        var radios = group.QuerySelectorAll("[role=radio]").Select(r => Plain(r.TextContent)).ToList();
        Assert.Equal(["English", "Deutsch", "Español", "Bosanski / Hrvatski / Srpski"], radios);

        var more = group.QuerySelector("[role=group]")!;
        Assert.Equal("More languages · machine-translated", cut.Find("#" + more.GetAttribute("aria-labelledby")).TextContent);
        Assert.Equal(["Español", "Bosanski / Hrvatski / Srpski"],
            more.QuerySelectorAll("[role=radio]").Select(r => Plain(r.TextContent)));
        Assert.Null(more.QuerySelector("button[aria-expanded], details"));
    }

    [Fact]
    public void The_group_title_wraps_only_at_the_dot()
    {
        var cut = Render<AppearanceSettings>();

        var parts = cut.FindAll(".lang-choice__title .lang-choice__part").Select(p => p.TextContent).ToList();

        Assert.Equal(["More languages", "machine-translated"], parts);
    }

    [Fact]
    public void A_long_language_name_wraps_only_after_a_slash()
    {
        var cut = Render<AppearanceSettings>();

        var bks = cut.FindAll("[role=radio]").Single(r => r.TextContent.Contains("Bosanski", StringComparison.Ordinal));
        var parts = bks.QuerySelectorAll(".lang-choice__part").Select(p => p.TextContent).ToList();

        Assert.Equal(["Bosanski\u00A0/", "Hrvatski\u00A0/", "Srpski"], parts);
    }

    private static string Plain(string text) => text.Replace('\u00A0', ' ').Trim();

    [Fact]
    public void Choosing_a_machine_translated_language_switches_the_app()
    {
        var cut = Render<AppearanceSettings>();

        cut.FindAll("[role=radio]").Single(r => r.TextContent.Contains("Español", StringComparison.Ordinal)).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("es", Settings.Current.Preferences.Culture);
            Assert.Equal("true", cut.FindAll("[role=radio]").Single(r => r.TextContent.Contains("Español", StringComparison.Ordinal))
                .GetAttribute("aria-checked"));
            Assert.Equal("Idioma", cut.Find("#lang-label").TextContent);
        });
    }
}
