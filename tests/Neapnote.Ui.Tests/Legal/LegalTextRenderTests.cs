using System.Globalization;
using AngleSharp.Html.Parser;
using Neapnote.Ui.Legal;

namespace Neapnote.Ui.Tests.Legal;

/// <summary>How the embedded legal text is written out as HTML for the page.</summary>
public class LegalTextRenderTests
{
    private static readonly HtmlParser Parser = new();

    [Theory]
    [InlineData("de", "de", true)]
    [InlineData("de-AT", "de", true)]
    [InlineData("en", "en", true)]
    [InlineData("es", "en", false)]
    [InlineData("bs", "en", false)]
    public void German_shows_German_and_every_other_language_English(string culture, string language, bool own)
    {
        var info = CultureInfo.GetCultureInfo(culture);

        Assert.Equal(language, LegalText.Language(info));
        Assert.Equal(own, LegalText.IsOwnLanguage(info));
    }

    [Fact]
    public void Body_cells_after_the_first_carry_their_column_name()
    {
        var html = LegalText.Render(
            "<table><thead><tr><th>Data</th><th>Purpose</th></tr></thead>"
            + "<tbody><tr data-kinds=\"steps\"><td>Steps</td><td>To show <strong>movement</strong>.</td></tr></tbody></table>");

        var cells = Parser.ParseDocument(html).QuerySelectorAll("tbody td");
        Assert.Empty(cells[0].QuerySelectorAll(".legal__label"));
        Assert.Equal("Purpose", cells[1].QuerySelector("span.legal__label")!.TextContent);
        Assert.Equal("PurposeTo show movement.", cells[1].TextContent);
    }

    [Fact]
    public void Empty_elements_are_closed_as_html_and_only_ids_and_labels_remain_as_attributes()
    {
        var html = LegalText.Render("<section><h2 id=\"a\">A</h2><p/><table><thead><tr><th>X</th><th>Y</th></tr></thead>"
            + "<tbody><tr data-kinds=\"k\"><td>1</td><td/></tr></tbody></table></section>");

        Assert.DoesNotContain("/>", html);
        Assert.DoesNotContain("data-kinds", html);
        Assert.Contains("<p></p>", html);
        var attributes = Parser.ParseDocument(html).Body!.QuerySelectorAll("*")
            .SelectMany(e => e.Attributes.Select(a => $"{e.LocalName}.{a.Name}"))
            .Distinct()
            .Order();
        Assert.Equal(["h2.id", "span.class"], attributes);
    }

    [Fact]
    public void Text_is_encoded()
    {
        Assert.Equal("<p>a &lt;b&gt; &amp; &quot;c&quot; „d“</p>", LegalText.Render("<p>a &lt;b&gt; &amp; \"c\" „d“</p>"));
    }

    [Theory]
    [InlineData("<a>link</a>")]
    [InlineData("<script>x</script>")]
    [InlineData("<p class=\"x\">a</p>")]
    [InlineData("<p onclick=\"x\">a</p>")]
    [InlineData("<h3 id=\"x\">a</h3>")]
    [InlineData("<td data-kinds=\"x\">a</td>")]
    [InlineData("<p><!-- c --></p>")]
    [InlineData("<p xmlns=\"urn:x\">a</p>")]
    public void Anything_outside_the_plain_elements_throws(string fragment)
    {
        Assert.Throws<InvalidOperationException>(() => LegalText.Render(fragment));
    }

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void The_privacy_policy_renders_with_every_section(string language)
    {
        var document = Parser.ParseDocument(LegalText.Privacy(language).Value);

        Assert.Contains(document.QuerySelectorAll("h2"), h => h.Id == "health-connect");
        Assert.All(document.QuerySelectorAll("tbody tr"), r => Assert.Single(r.QuerySelectorAll(".legal__label")));
    }
}
