using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Platform;
using Neapnote.Ui.Links;
using Neapnote.Ui.Pages;
using Neapnote.Ui.Tests.Backup;

namespace Neapnote.Ui.Tests.Links;

/// <summary>The project's addresses as links: where they lead, how they say so, and what happens when no app opens them.</summary>
public class ProjectLinkTests : UiTestContext
{
    private readonly FakeLinks _links = new();
    private readonly FakeClipboard _clipboard = new();

    public ProjectLinkTests()
    {
        Services.AddSingleton<IExternalLinkService>(_links);
        Services.AddSingleton<IClipboardService>(_clipboard);
        Services.AddSingleton<IAppInfo>(new FixedAppInfo());
    }

    private async Task UseCultureAsync(string culture)
    {
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Culture = culture });
    }

    private static List<string?> OutsideTargets(IRenderedComponent<AboutPage> cut) =>
        cut.FindAll("a").Select(a => a.GetAttribute("href")).Where(h => h!.Contains(':', StringComparison.Ordinal)).ToList();

    [Theory]
    [InlineData("en", "https://neapnote.github.io/security", "https://neapnote.github.io/disclosure")]
    [InlineData("de", "https://neapnote.github.io/de/security", "https://neapnote.github.io/de/disclosure")]
    [InlineData("es", "https://neapnote.github.io/security", "https://neapnote.github.io/disclosure")]
    [InlineData("bs", "https://neapnote.github.io/security", "https://neapnote.github.io/disclosure")]
    public async Task About_leads_outside_only_to_the_projects_own_addresses(string culture, string security, string disclosure)
    {
        await UseCultureAsync(culture);

        var cut = Render<AboutPage>();

        Assert.Equal([security, "mailto:neapnote@proton.me", disclosure, "https://neapnote.github.io/"], OutsideTargets(cut));
        Assert.All(OutsideTargets(cut), h => Assert.True(ExternalLinkGuard.IsAllowed(new Uri(h!))));
        // The rows that stay in the app keep their chevron and their own targets.
        Assert.Equal(["settings", "settings/privacy", "settings/about/licenses"],
            cut.FindAll("a").Select(a => a.GetAttribute("href")).Where(h => !h!.Contains(':', StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Every_outside_link_says_so_to_a_screen_reader_and_shows_the_icon()
    {
        await UseCultureAsync("de");

        var cut = Render<AboutPage>();

        var outside = cut.FindAll("a").Where(a => a.GetAttribute("href")!.Contains(':', StringComparison.Ordinal)).ToList();
        Assert.Equal(4, outside.Count);
        Assert.All(outside, a =>
        {
            Assert.Equal("öffnet außerhalb der App", a.QuerySelector(".visually-hidden")!.TextContent);
            Assert.Equal("true", a.QuerySelector("svg.ext-icon")!.GetAttribute("aria-hidden"));
        });
    }

    [Theory]
    [InlineData("en", "How neapnote encrypts your entries:", "neapnote.github.io/security")]
    [InlineData("de", "Wie neapnote deine Einträge verschlüsselt:", "neapnote.github.io/de/security")]
    [InlineData("es", "Cómo cifra neapnote tus entradas:", "neapnote.github.io/security")]
    [InlineData("bs", "Kako neapnote šifruje tvoje unose:", "neapnote.github.io/security")]
    public async Task A_sentence_keeps_its_words_and_puts_the_address_below_as_a_link(string culture, string sentence, string address)
    {
        await UseCultureAsync(culture);

        var line = Render<AboutPage>().Find("p.link-line.about__security");

        Assert.Equal(sentence, line.FirstChild!.TextContent.Trim());
        Assert.NotNull(line.QuerySelector("br"));
        Assert.Equal(address, line.QuerySelector("a.ext-link .ext-link__address")!.TextContent);
    }

    [Fact]
    public async Task The_support_sentence_stands_in_a_card_of_its_own_and_links_the_start_page()
    {
        await UseCultureAsync("de");

        var cut = Render<AboutPage>();

        var card = cut.Find("main > section.about__support");
        Assert.Equal("Mehr über das Projekt und wie du es unterstützen kannst:", card.QuerySelector("p")!.FirstChild!.TextContent.Trim());
        Assert.Equal("https://neapnote.github.io/", card.QuerySelector("a")!.GetAttribute("href"));
        Assert.Null(card.Closest(".settings-group"));
    }

    [Fact]
    public async Task A_tap_opens_the_address_and_shows_nothing_more()
    {
        await UseCultureAsync("de");
        var cut = Render<AboutPage>();

        cut.Find(".about__security a").Click();
        cut.Find(".about__email").Click();

        cut.WaitForAssertion(() => Assert.Equal(
            [new Uri("https://neapnote.github.io/de/security"), new Uri("mailto:neapnote@proton.me")], _links.Opened));
        Assert.Empty(cut.FindAll(".link-status"));
        Assert.Null(_clipboard.CopiedPlain);
    }

    [Fact]
    public async Task When_no_app_opens_it_the_address_is_copied_and_the_line_says_so()
    {
        _links.Opens = false;
        await UseCultureAsync("de");
        var cut = Render<AboutPage>();

        cut.Find(".about__email").Click();

        cut.WaitForAssertion(() => Assert.Equal(
            "Keine passende App gefunden. Die Adresse ist kopiert.", Normalize(cut.Find(".about__email .link-status").TextContent)));
        Assert.Equal("neapnote@proton.me", _clipboard.CopiedPlain);
        Assert.Equal("status", cut.Find(".about__email .link-status").GetAttribute("role"));
    }

    [Fact]
    public async Task When_copying_is_refused_too_only_the_first_sentence_stands()
    {
        _links.Opens = false;
        _clipboard.Supported = false;
        await UseCultureAsync("en");
        var cut = Render<AboutPage>();

        cut.Find(".about__security a").Click();

        cut.WaitForAssertion(() => Assert.Equal("No app found to open this.", Normalize(cut.Find(".link-status").TextContent)));
    }

    [Fact]
    public async Task An_address_breaks_only_after_a_slash()
    {
        await UseCultureAsync("de");

        var value = Render<AboutPage>().Find(".about__disclosure .info-row__value");

        Assert.Equal("neapnote.github.io/de/disclosure", value.TextContent);
        Assert.Equal(2, value.QuerySelectorAll("wbr").Length);
    }

    [Fact]
    public async Task The_method_page_and_the_privacy_policy_link_their_pages()
    {
        await UseCultureAsync("de");

        Services.GetRequiredService<NavigationManager>().NavigateTo("analysis/method");
        var method = Render<AnalysisMethodPage>();
        Services.GetRequiredService<NavigationManager>().NavigateTo("settings/privacy");
        var privacy = Render<PrivacyPage>();

        Assert.Equal("https://neapnote.github.io/de/statistics", method.Find(".analysis-method__docs a.ext-link").GetAttribute("href"));
        Assert.Equal("https://neapnote.github.io/de/privacy", privacy.Find(".legal__web a.ext-link").GetAttribute("href"));
        // The policy text itself keeps its addresses as text: the same file goes to the website.
        Assert.Empty(privacy.FindAll(".legal__text a"));
    }

    private static string Normalize(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private sealed class FakeLinks : IExternalLinkService
    {
        public bool Opens { get; set; } = true;

        public List<Uri> Opened { get; } = [];

        public bool IsAvailable => true;

        public Task<bool> OpenAsync(Uri address, CancellationToken cancellationToken = default)
        {
            if (Opens)
            {
                Opened.Add(address);
            }

            return Task.FromResult(Opens);
        }
    }

    private sealed class FixedAppInfo : IAppInfo
    {
        public string? Version => "1.0.0";
    }
}
