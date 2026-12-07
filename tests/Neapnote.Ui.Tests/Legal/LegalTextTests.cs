using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Neapnote.Core.Health;

namespace Neapnote.Ui.Tests.Legal;

/// <summary>
/// The privacy policy ships as embedded XHTML fragments in de and en only. The fragments are
/// shown as markup in the app and on the website, so they hold only a small set of plain elements: no links, scripts,
/// styles or external sources. Both languages have the same sections, every Health Connect kind has a purpose, and
/// the wording limits hold per sentence. The intended use (docs/INTENDED_USE.*.md) follows the same
/// wording limits.
/// </summary>
public partial class LegalTextTests
{
    public static TheoryData<string> Languages => new("de", "en");

    private static readonly HashSet<string> AllowedElements = new(StringComparer.Ordinal)
    {
        "section", "h2", "h3", "p", "ul", "li", "strong", "table", "thead", "tbody", "tr", "th", "td",
    };

    private static readonly HashSet<string> ProjectDomains = new(StringComparer.Ordinal) { "neapnote.github.io", "proton.me" };

    private static readonly HashSet<string> BlockElements = new(StringComparer.Ordinal) { "h2", "h3", "p", "li", "th", "td" };

    /// <summary>
    /// Sentences that may use a forbidden word, keyed by language and the start of the sentence, each with the reason.
    /// </summary>
    private static readonly IReadOnlyDictionary<(string Language, string SentenceStart), string> Allowed =
        new Dictionary<(string, string), string>
        {
            [("de", "Die App stellt keine Diagnosen")] = "The intended use has to say that the app makes no diagnoses.",
            [("en", "The app makes no diagnoses")] = "The intended use has to say that the app makes no diagnoses.",
        };

    [Theory]
    [MemberData(nameof(Languages))]
    public void The_privacy_policy_is_embedded(string language) =>
        Assert.False(string.IsNullOrWhiteSpace(LoadPrivacy(language)));

    [Theory]
    [MemberData(nameof(Languages))]
    public void The_privacy_policy_uses_only_plain_elements(string language)
    {
        var root = Parse(LoadPrivacy(language));

        Assert.DoesNotContain(root.DescendantNodes(), n => n is XComment or XProcessingInstruction or XCData or XDocumentType);
        Assert.All(root.Descendants(), e =>
        {
            Assert.Contains(e.Name.LocalName, AllowedElements);
            Assert.Equal(string.Empty, e.Name.NamespaceName);
            Assert.All(e.Attributes(), a => Assert.True(
                (e.Name.LocalName == "h2" && a.Name.LocalName == "id") || (e.Name.LocalName == "tr" && a.Name.LocalName == "data-kinds"),
                $"<{e.Name.LocalName} {a.Name}> is not allowed"));
        });
        Assert.All(root.Descendants("h2"), h => Assert.False(string.IsNullOrWhiteSpace((string?)h.Attribute("id"))));
    }

    [Fact]
    public void Both_languages_have_the_same_sections_and_rows()
    {
        var de = Parse(LoadPrivacy("de"));
        var en = Parse(LoadPrivacy("en"));

        Assert.Equal(Ids(de), Ids(en));
        Assert.Equal(de.Descendants("tr").Count(), en.Descendants("tr").Count());
        Assert.Equal(Kinds(de), Kinds(en));
        Assert.Equal(de.Descendants("li").Count(), en.Descendants("li").Count());

        static List<string> Ids(XElement root) => [.. root.Descendants("h2").Select(h => (string)h.Attribute("id")!)];
        static List<string> Kinds(XElement root) => [.. root.Descendants("tr").Select(r => (string?)r.Attribute("data-kinds") ?? "")];
    }

    /// <summary>Every kind the app reads has exactly one row with its purpose; a new kind without one fails here.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_health_connect_kind_has_a_purpose(string language)
    {
        var kinds = Parse(LoadPrivacy(language)).Descendants("tr")
            .SelectMany(r => ((string?)r.Attribute("data-kinds") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToList();

        Assert.Equal(kinds.Count, kinds.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(HealthKinds.All.Select(k => k.ToKey()).Order(StringComparer.Ordinal), kinds.Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void The_privacy_policy_keeps_the_wording_limits(string language) =>
        Assert.Empty(Offenders(language, Sentences(Parse(LoadPrivacy(language)))));

    [Theory]
    [MemberData(nameof(Languages))]
    public void The_intended_use_keeps_the_wording_limits(string language)
    {
        var sentences = IntendedUseSentences(language);

        Assert.True(sentences.Count > 15);
        Assert.Empty(Offenders(language, sentences));
    }

    [Fact]
    public void Allowed_sentences_still_need_the_exception()
    {
        Assert.All(Allowed, a =>
        {
            Assert.False(string.IsNullOrWhiteSpace(a.Value));
            var sentences = Sentences(Parse(LoadPrivacy(a.Key.Language))).Concat(IntendedUseSentences(a.Key.Language));
            Assert.Contains(sentences, s => s.StartsWith(a.Key.SentenceStart, StringComparison.Ordinal)
                && (Wording.IsForbidden(s, a.Key.Language) || !Wording.ConnectionsArePossibleOnly(s)));
        });
    }

    /// <summary>Deleting removes data from the database file; the texts never promise more.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void Nothing_promises_complete_deletion(string language)
    {
        var text = string.Join(" ", Sentences(Parse(LoadPrivacy(language))).Concat(IntendedUseSentences(language)));

        Assert.DoesNotMatch(CompleteDeletion(), text);
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Only_the_project_addresses_appear(string language)
    {
        var text = LoadPrivacy(language) + IntendedUse(language);

        Assert.DoesNotContain("http", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("www.", text, StringComparison.OrdinalIgnoreCase);
        Assert.All(EMail().Matches(text), m => Assert.Equal("neapnote@proton.me", m.Value));
        Assert.All(Domain().Matches(text), m => Assert.Contains(m.Value, ProjectDomains));
    }

    /// <summary>A placeholder would ship in every app build from main; only the website's disclosure has them.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void No_placeholder_is_left(string language) =>
        Assert.DoesNotContain("⟦", LoadPrivacy(language) + IntendedUse(language), StringComparison.Ordinal);

    [Theory]
    [MemberData(nameof(Languages))]
    public void The_product_name_is_written_in_lower_case(string language)
    {
        var text = LoadPrivacy(language) + IntendedUse(language);

        Assert.All(ProductName().Matches(text), m => Assert.Equal("neapnote", m.Value));
    }

    [Fact]
    public void Both_languages_carry_the_same_date()
    {
        var de = Date(LoadPrivacy("de"), "Stand: ", "d. MMMM yyyy", "de-DE");
        var en = Date(LoadPrivacy("en"), "Last updated: ", "d MMMM yyyy", "en-GB");

        Assert.Equal(de, en);

        static DateOnly Date(string text, string label, string format, string culture)
        {
            var start = text.IndexOf(label, StringComparison.Ordinal);
            Assert.True(start >= 0, label);
            var value = text[(start + label.Length)..text.IndexOf('<', start)].Trim();
            return DateOnly.ParseExact(value, format, CultureInfo.GetCultureInfo(culture));
        }
    }

    [Theory]
    [InlineData("Werte werden endgültig gelöscht.", true)]
    [InlineData("Die Daten sind restlos entfernt.", true)]
    [InlineData("Werte werden dauerhaft entfernt.", true)]
    [InlineData("Values are permanently removed.", true)]
    [InlineData("The data is completely erased.", true)]
    [InlineData("The device is wiped.", true)]
    [InlineData("neapnote entfernt sie aus der Datenbankdatei.", false)]
    [InlineData("neapnote removes them from the database file.", false)]
    public void The_deletion_check_finds_promises(string text, bool expected) =>
        Assert.Equal(expected, CompleteDeletion().IsMatch(text));

    [Fact]
    public void Sentences_end_at_block_boundaries()
    {
        var root = Parse("<ul><li>Eins ohne Punkt</li><li>Zwei. Drei</li></ul><table><tr><td>A</td><td>B</td></tr></table>");

        List<string> expected = ["Eins ohne Punkt", "Zwei.", "Drei", "A", "B"];
        Assert.Equal(expected, Sentences(root));
    }

    private static List<string> Offenders(string language, IEnumerable<string> sentences) =>
        [.. sentences.Where(s => !Allowed.Keys.Any(a => a.Language == language && s.StartsWith(a.SentenceStart, StringComparison.Ordinal))
            && (Wording.IsForbidden(s, language) || !Wording.ConnectionsArePossibleOnly(s)))];

    private static string LoadPrivacy(string language)
    {
        var name = $"Neapnote.Ui.Legal.privacy.{language}.html";
        using var stream = typeof(UiCultures).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"{name} is not embedded");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string IntendedUse(string language) =>
        File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", $"INTENDED_USE.{language}.md"));

    /// <summary>The intended use as sentences: one block per line, Markdown markers removed.</summary>
    private static List<string> IntendedUseSentences(string language) =>
        [.. IntendedUse(language).Split('\n')
            .Select(l => MarkdownMarker().Replace(l, "").Trim())
            .Where(l => l.Length > 0)
            .SelectMany(SplitSentences)];

    private static XElement Parse(string fragment)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader($"<root>{fragment}</root>"), settings);
        return XElement.Load(reader, LoadOptions.None);
    }

    /// <summary>Every block element (heading, paragraph, list item, cell) ends a sentence, as do . ! ?</summary>
    private static List<string> Sentences(XElement root) =>
        [.. root.Descendants().Where(e => BlockElements.Contains(e.Name.LocalName)).Select(OwnText).SelectMany(SplitSentences)];

    private static string OwnText(XElement block) => string.Concat(block.Nodes().Select(n => n switch
    {
        XText t => t.Value,
        XElement e when !BlockElements.Contains(e.Name.LocalName) => OwnText(e),
        _ => " ",
    }));

    private static IEnumerable<string> SplitSentences(string text) =>
        SentenceEnd().Split(Whitespace().Replace(text, " ").Trim()).Where(s => s.Length > 0);

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir.FullName, "Neapnote.slnx")))
        {
            dir = dir.Parent ?? throw new FileNotFoundException("Neapnote.slnx");
        }

        return dir.FullName;
    }

    [GeneratedRegex(@"\b(restlos\w*|endgültig\w*|vollständig\s+gelöscht|dauerhaft\w*|unwiderruflich\w*|für\s+immer|permanent\w*|"
        + @"completely\s+(deleted|erased|removed)|securely\s+deleted|wiped|irreversibl\w*)\b", RegexOptions.IgnoreCase)]
    private static partial Regex CompleteDeletion();

    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex SentenceEnd();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"^(#+|-|\*)\s*|\*")]
    private static partial Regex MarkdownMarker();

    [GeneratedRegex(@"[\w.+-]+@[\w-]+(\.[\w-]+)+")]
    private static partial Regex EMail();

    [GeneratedRegex(@"\b[\w-]+(\.[\w-]+)*\.(io|me|com|org|net|at|de|eu)\b")]
    private static partial Regex Domain();

    [GeneratedRegex(@"\bneapnote\b", RegexOptions.IgnoreCase)]
    private static partial Regex ProductName();
}
