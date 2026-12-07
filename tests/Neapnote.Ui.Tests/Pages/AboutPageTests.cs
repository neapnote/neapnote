using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Platform;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>"About neapnote": version, disclaimer, no-warranty note, encryption explanation, contact, disclosure, support line, privacy,
/// licences and the line at the end.</summary>
public class AboutPageTests : UiTestContext
{
    public static TheoryData<string, string, string, string, string> Languages => new()
    {
        { "en", "About neapnote", "provided without warranty", "neapnote.github.io/disclosure", "How neapnote encrypts your entries: neapnote.github.io/security" },
        { "de", "Über neapnote", "ohne Gewähr bereitgestellt", "neapnote.github.io/de/disclosure", "Wie neapnote deine Einträge verschlüsselt: neapnote.github.io/de/security" },
        { "es", "Acerca de neapnote", "sin garantía", "neapnote.github.io/disclosure", "Cómo cifra neapnote tus entradas: neapnote.github.io/security" },
        { "bs", "O aplikaciji neapnote", "bez garancije", "neapnote.github.io/disclosure", "Kako neapnote šifruje tvoje unose: neapnote.github.io/security" },
    };

    private async Task<IRenderedComponent<AboutPage>> RenderAsync(string culture, string? version = "1.0.0")
    {
        Services.AddSingleton<IAppInfo>(new FixedAppInfo(version));
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Culture = culture });
        return Render<AboutPage>();
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public async Task Every_language_shows_the_whole_page(string culture, string title, string noWarranty, string disclosure, string security)
    {
        var cut = await RenderAsync(culture);

        Assert.Equal(title, cut.Find("h1").TextContent);
        Assert.EndsWith("1.0.0", cut.Find(".about__version").TextContent);
        Assert.Contains(noWarranty, cut.Find("main").TextContent);
        Assert.Equal("neapnote@proton.me", cut.Find(".about__email .info-row__value").TextContent);
        Assert.Equal(disclosure, cut.Find(".about__disclosure .info-row__value").TextContent);
        Assert.Equal(security, cut.Find("main > p.about__security").TextContent);
        Assert.EndsWith(": neapnote.github.io", cut.Find(".about__support").TextContent);
        Assert.Equal("settings/privacy", cut.Find("nav a.list-row").GetAttribute("href"));
    }

    [Fact]
    public async Task The_disclaimer_and_the_note_stand_in_english()
    {
        var cut = await RenderAsync("en");

        var paragraphs = cut.FindAll("main > p").Select(p => p.TextContent).ToList();
        Assert.Contains("neapnote is a personal diary for self-observation. It is not a medical device and gives no medical "
            + "assessment or treatment advice. Talk to your doctor about your health questions.", paragraphs);
        Assert.Contains("neapnote is a free hobby project and is provided without warranty. Using it is voluntary and your "
            + "own responsibility. Your entries exist only on your device: a backup can protect against loss.", paragraphs);
        Assert.Contains("Please don't send any health data.", cut.Find(".about__email").TextContent);
    }

    [Fact]
    public async Task Without_a_version_the_line_is_left_out()
    {
        var cut = await RenderAsync("en", version: null);

        Assert.Empty(cut.FindAll(".about__version"));
    }

    [Fact]
    public async Task Without_a_host_for_links_nothing_leads_out_of_the_app()
    {
        var cut = await RenderAsync("de");

        Assert.Equal(["settings", "settings/privacy", "settings/about/licenses"], cut.FindAll("a").Select(a => a.GetAttribute("href")));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("bs")]
    public async Task The_page_ends_with_a_quiet_line_whose_heart_is_left_to_the_eye(string culture)
    {
        var cut = await RenderAsync(culture);

        var footer = cut.Find("main > footer.about__footer");
        Assert.Equal("FOOTER", cut.Find("main").LastElementChild!.TagName);
        Assert.Equal("Made with love", footer.TextContent.Trim());
        Assert.Equal("true", footer.QuerySelector("svg.about__heart")!.GetAttribute("aria-hidden"));
        Assert.Equal("en", footer.GetAttribute("lang"));
    }

    private sealed class FixedAppInfo(string? version) : IAppInfo
    {
        public string? Version => version;
    }
}
