using Bunit;
using Neapnote.Ui.Legal;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>The licences page and the page of one long licence text, in every language.</summary>
public class LicensesPageTests : UiTestContext
{
    private async Task UseCultureAsync(string culture)
    {
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Culture = culture });
    }

    [Theory]
    [InlineData("en", "Open-source licences", false)]
    [InlineData("de", "Open-Source-Lizenzen", true)]
    [InlineData("es", "Licencias de código abierto", true)]
    [InlineData("bs", "Licence otvorenog koda", true)]
    public async Task Every_language_shows_the_frame_and_says_when_the_texts_are_english(string culture, string title, bool englishOnly)
    {
        await UseCultureAsync(culture);

        var cut = Render<LicensesPage>();

        Assert.Equal(title, cut.Find("h1").TextContent);
        Assert.Equal(englishOnly, cut.FindAll(".legal__language").Count == 1);
        Assert.Equal("en", cut.Find(".legal__text").GetAttribute("lang"));
    }

    [Fact]
    public async Task Every_row_of_the_file_becomes_a_card()
    {
        await UseCultureAsync("en");

        var cut = Render<LicensesPage>();

        var document = ThirdPartyNotices.Document;
        var rows = document.Section("Packages")!.Table!.Rows.Count + document.Section("Fonts")!.Table!.Rows.Count;
        Assert.Equal(rows, cut.FindAll(".legal__text tbody tr").Count);
    }

    [Fact]
    public async Task A_card_shows_its_cells_under_their_column_names_and_leaves_out_empty_ones()
    {
        await UseCultureAsync("en");

        var cut = Render<LicensesPage>();

        var card = Assert.Single(cut.FindAll(".legal__text tr"), r => r.QuerySelector("td")!.TextContent == "SQLitePCLRaw.*");
        Assert.Equal("SQLitePCLRaw.*", card.QuerySelector("td code")!.TextContent);
        Assert.Equal(["Version", "License", "Copyright", "Source"], card.QuerySelectorAll(".legal__label").Select(l => l.TextContent));
        Assert.Contains("Copyright 2014-2024 SourceGear, LLC", card.TextContent);
    }

    [Fact]
    public async Task The_notice_column_shows_the_titles_of_the_notices()
    {
        await UseCultureAsync("en");

        var cut = Render<LicensesPage>();

        var card = Assert.Single(cut.FindAll(".legal__text tr"), r => r.QuerySelector("td")!.TextContent == "Microsoft.Extensions.*");
        var notice = card.QuerySelectorAll("td").Single(td => td.QuerySelector(".legal__label")?.TextContent == "Notice");
        Assert.Equal("Notice.NET runtime, ASP.NET Core", notice.TextContent.Trim());
    }

    [Fact]
    public async Task Each_licence_text_is_folded_under_its_name()
    {
        await UseCultureAsync("en");

        var cut = Render<LicensesPage>();

        Assert.Equal(["MIT", "Apache-2.0", "BSD-2-Clause", "OFL-1.1", "blessing"],
            cut.FindAll("details.license-text summary").Select(s => s.TextContent.Trim()));
        Assert.All(cut.FindAll("details.license-text"), d => Assert.False(d.HasAttribute("open")));
        Assert.Contains("Permission is hereby granted", cut.Find("details.license-text pre").TextContent);
    }

    [Fact]
    public async Task Links_lead_only_to_the_pages_of_the_app()
    {
        await UseCultureAsync("de");

        var cut = Render<LicensesPage>();

        var expected = new[] { "settings/about", "settings/about/licenses/neapnote" }
            .Concat(ThirdPartyNotices.Notices.Select(n => $"settings/about/licenses/{n.Name}"));
        Assert.Equal(expected, cut.FindAll("a").Select(a => a.GetAttribute("href")));
    }

    [Theory]
    [InlineData("dotnet-runtime", ".NET runtime", "dotnet-runtime.txt", ".NET Runtime uses third-party libraries")]
    [InlineData("neapnote", "neapnote", "GNU General Public License v3.0", "GNU GENERAL PUBLIC LICENSE")]
    public async Task A_notice_page_shows_title_source_and_text(string name, string title, string source, string start)
    {
        await UseCultureAsync("de");

        var cut = Render<LicenseNoticePage>(p => p.Add(x => x.Name, name));

        Assert.Equal(title, cut.Find("h1").TextContent);
        Assert.Equal(source, cut.Find(".licenses__source").TextContent);
        Assert.StartsWith(start, cut.Find("pre.licenses__notice").TextContent.TrimStart());
        Assert.Equal("settings/about/licenses", cut.Find("a.button--quiet").GetAttribute("href"));
    }

    [Theory]
    [InlineData("../dotnet-runtime")]
    [InlineData("LICENSE")]
    [InlineData("unknown")]
    public async Task An_unknown_name_shows_a_line_instead_of_a_text(string name)
    {
        await UseCultureAsync("de");

        var cut = Render<LicenseNoticePage>(p => p.Add(x => x.Name, name));

        Assert.Equal("Diesen Hinweis gibt es nicht.", cut.Find(".licenses__unknown").TextContent);
        Assert.Empty(cut.FindAll("pre"));
    }
}
