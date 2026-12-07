using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Analysis;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>"How the analysis works".</summary>
public class AnalysisMethodPageTests : UiTestContext
{
    private IRenderedComponent<AnalysisMethodPage> RenderFrom(string query)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("analysis/method" + query);
        return Render<AnalysisMethodPage>();
    }

    [Theory]
    [InlineData("", "analysis")]
    [InlineData("?from=explanations", "settings/explanations")]
    [InlineData("?from=https://example.org", "analysis")]
    public void Back_leads_where_one_came_from_and_never_elsewhere(string query, string expected)
    {
        Assert.Equal(expected, RenderFrom(query).Find("a.button--quiet").GetAttribute("href"));
    }

    [Theory]
    [InlineData("en", "In detail, with all formulas and measurements: neapnote.github.io/statistics")]
    [InlineData("de", "Ausführlich, mit allen Formeln und Messwerten: neapnote.github.io/de/statistics")]
    [InlineData("es", "En detalle, con todas las fórmulas y mediciones: neapnote.github.io/statistics")]
    [InlineData("bs", "Detaljno, sa svim formulama i mjerenjima: neapnote.github.io/statistics")]
    public async Task Without_a_host_for_links_the_statistics_documentation_is_named_as_text(string culture, string line)
    {
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Culture = culture });

        var docs = RenderFrom("").Find(".analysis-method__docs");

        Assert.Equal(line, docs.TextContent);
        Assert.Empty(docs.QuerySelectorAll("a"));
    }

    [Fact]
    public void The_example_is_drawn_as_two_rows_of_dots_and_the_checks_with_one_chance_hit()
    {
        var cut = RenderFrom("");

        Assert.Equal([(9, 12), (3, 12)], cut.FindAll(".hint__dots")
            .Select(r => (r.QuerySelectorAll("li.with").Length, r.QuerySelectorAll("li").Length)));
        Assert.Equal(["Before 9\u00a0of\u00a012 crashes", "Before 25 of 100 days without a crash; scaled to 12: 3"],
            cut.FindAll(".analysis-method__compare p").Select(p => p.TextContent));
        Assert.Equal(AnalysisExample.Checks, cut.FindAll(".analysis-method__checks i").Count);
        Assert.Single(cut.FindAll(".analysis-method__checks i.on"));
        Assert.Equal("medium", cut.Find(".strength").TextContent.Trim());
    }

    [Fact]
    public void Rules_and_example_figures_stand_in_the_text()
    {
        var text = RenderFrom("").Find("main").TextContent.Replace('\u00a0', ' ');

        Assert.Contains("looks at the 3 days before it", text);
        Assert.Contains("Suppose housework and crashes were not connected in this example.", text);
        Assert.Contains("9 or more would come up only about 4 times in 10,000", text);
        Assert.Contains("checks around 100 features", text);
        Assert.Contains("(75 % instead of 25 %). Together that makes “medium”.", text);
        Assert.Contains("before 7 of 10 crashes, housework was logged in the 3 days before. For days without a crash, this was so for only 30 of 100.", text);
        Assert.Contains("more than twice as often (70 % instead of 30 %)", text);
        Assert.Contains("But the app often checks around 100 features", text);
        Assert.Contains("100 checks, on average one chance result (coloured)", text);
        Assert.Contains("housework before 9 of 12 crashes), however, would rarely come up by chance even with 100 checks", text);
        Assert.Contains("Coffee on 6 of 10 days", text);
        Assert.Contains("(about 94 times in 100). Even before 10 of 10 crashes", text);
        Assert.Contains("at least 28 days logged and 3 crashes; the last 730 days", text);
        Assert.DoesNotContain("alcohol", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Technical_terms_wait_behind_a_button()
    {
        var cut = RenderFrom("");
        Assert.All(new[] { "p-value", "Lift", "Binomial", "Benjamini", "Fisher", "Mann-Whitney" }, t => Assert.DoesNotContain(t, cut.Markup));
        Assert.Equal("false", cut.Find(".hint__toggle").GetAttribute("aria-expanded"));

        cut.Find(".hint__toggle").Click();

        Assert.Equal("true", cut.Find(".hint__toggle").GetAttribute("aria-expanded"));
        Assert.Equal(["Binomial test:", "Benjamini-Hochberg:", "Lift:", "Strength:", "Fisher’s test:", "Mann-Whitney test:"],
            cut.FindAll(".hint__details strong").Select(s => s.TextContent));
        var terms = cut.Find(".hint__details").TextContent.Replace('\u00a0', ' ');
        Assert.Contains("p-value (0.0004 in the example)", terms);
        Assert.Contains("(0.04 in the example)", terms);
        Assert.Contains("75 % ÷ 25 % = 3 in the example", terms);
        Assert.Contains("clear: q at most 0.01 and lift at least 2 · medium: 0.05 and 1.5 · weak: 0.10 and 1.25. Also at least 3 crashes", terms);
        Assert.Contains("the 2 days after them", terms);
        Assert.Contains("lowest quarter", terms);
        Assert.Contains("within 3 days after days with the feature", terms);
        Assert.Contains("after 9 of 30 days compared with 11 of 90", terms);
        Assert.Contains("9\u00a0of\u00a030", cut.Find(".hint__details").TextContent);
        Assert.Contains("11\u00a0of\u00a090", cut.Find(".hint__details").TextContent);
        Assert.Contains("All values are sorted by size", terms);
        Assert.Contains("Both run alongside and decide nothing", terms);
    }
}
