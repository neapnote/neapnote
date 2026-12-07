using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>The privacy policy under its two routes and in every language.</summary>
public class PrivacyPageTests : UiTestContext
{
    private async Task<IRenderedComponent<PrivacyPage>> RenderAsync(string route, string culture = "en")
    {
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Culture = culture });
        Services.GetRequiredService<NavigationManager>().NavigateTo(route);
        return Render<PrivacyPage>();
    }

    [Theory]
    [InlineData("settings/privacy", "settings/about")]
    [InlineData("settings/health/privacy", "settings/health")]
    public async Task Back_leads_to_where_the_route_belongs(string route, string back)
    {
        var cut = await RenderAsync(route);

        Assert.Equal(back, cut.Find("a.button--quiet").GetAttribute("href"));
    }

    [Theory]
    [InlineData("en", "Privacy policy", "At a glance", "neapnote.github.io/privacy")]
    [InlineData("de", "Datenschutzerklärung", "Auf einen Blick", "neapnote.github.io/de/privacy")]
    [InlineData("es", "Declaración de privacidad", "At a glance", "neapnote.github.io/privacy")]
    [InlineData("bs", "Izjava o privatnosti", "At a glance", "neapnote.github.io/privacy")]
    public async Task Every_language_shows_the_full_text_and_the_address(string culture, string title, string firstSection, string address)
    {
        var cut = await RenderAsync("settings/privacy", culture);

        Assert.Equal(title, cut.Find("h1").TextContent);
        Assert.Equal(firstSection, cut.Find(".legal__text h2").TextContent);
        Assert.EndsWith(address, cut.Find(".legal__web").TextContent);
        Assert.Contains(cut.FindAll(".legal__text h2"), h => h.Id == "health-connect");
    }

    [Theory]
    [InlineData("en", false)]
    [InlineData("de", false)]
    [InlineData("es", true)]
    [InlineData("bs", true)]
    public async Task Only_a_language_without_its_own_text_says_so_and_marks_the_text_as_english(string culture, bool fallback)
    {
        var cut = await RenderAsync("settings/privacy", culture);

        Assert.Equal(fallback, cut.FindAll(".legal__language").Count == 1);
        Assert.Equal(fallback ? "en" : null, cut.Find(".legal__text").GetAttribute("lang"));
    }

    [Fact]
    public async Task Table_rows_carry_their_column_names()
    {
        var cut = await RenderAsync("settings/privacy");

        var rows = cut.FindAll(".legal__text tbody tr");
        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.Equal("Purpose", r.QuerySelector(".legal__label")!.TextContent));
    }

    [Fact]
    public async Task Only_the_health_route_starts_at_the_health_connect_section()
    {
        var module = JSInterop.SetupModule("./_content/Neapnote.Ui/js/legal.js");
        module.SetupVoid("showSection", "health-connect");

        await RenderAsync("settings/privacy");
        Assert.Empty(module.Invocations);
        await DisposeComponentsAsync();

        await RenderAsync("settings/health/privacy");
        Assert.Single(module.Invocations, i => i.Identifier == "showSection");
    }

    [Fact]
    public async Task Opened_again_from_health_connect_while_shown_it_jumps_and_leads_back_there()
    {
        var module = JSInterop.SetupModule("./_content/Neapnote.Ui/js/legal.js");
        module.SetupVoid("showSection", "health-connect");
        var navigation = Services.GetRequiredService<NavigationManager>();
        var cut = await RenderAsync("settings/privacy");

        navigation.NavigateTo("settings/health/privacy");

        cut.WaitForAssertion(() => Assert.Single(module.Invocations, i => i.Identifier == "showSection"));
        Assert.Equal("settings/health", cut.Find("a.button--quiet").GetAttribute("href"));

        navigation.NavigateTo("settings/health/privacy");

        cut.WaitForAssertion(() => Assert.Equal(2, module.Invocations.Count(i => i.Identifier == "showSection")));
    }
}
