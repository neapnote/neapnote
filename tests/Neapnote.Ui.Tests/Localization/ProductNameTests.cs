using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Neapnote.Ui.Tests.Localization;

/// <summary>
/// The product name is always written in lower case ("neapnote"), except at the start of the two onboarding
/// texts (welcome and disclaimer, page 2 and 3), where it opens the sentence as "Neapnote". The former name is gone
/// from every visible text, including the DevTools strings.
/// </summary>
public partial class ProductNameTests
{
    private static readonly HashSet<string> SentenceStartKeys = new(StringComparer.Ordinal)
    {
        "Onboarding_WelcomeText",
        "Onboarding_DisclaimerText",
    };

    public static TheoryData<string> ResourceFiles() => new(Files());

    private static IEnumerable<string> Files()
    {
        var root = RepositoryRoot();
        return Directory.EnumerateFiles(Path.Combine(root, "src", "Neapnote.Ui", "Resources"), "Strings*.resx")
            .Concat(Directory.EnumerateFiles(Path.Combine(root, "src", "Neapnote.DevTools", "Resources"), "DevStrings*.resx"))
            .Select(path => Path.GetRelativePath(root, path))
            .Order(StringComparer.Ordinal);
    }

    [Fact]
    public void Both_string_tables_and_their_translations_are_checked()
    {
        var names = Files().Select(Path.GetFileName).ToList();

        Assert.Contains("Strings.resx", names);
        Assert.Contains("Strings.de.resx", names);
        Assert.Contains("DevStrings.resx", names);
        Assert.Contains("DevStrings.de.resx", names);
    }

    [Theory]
    [MemberData(nameof(ResourceFiles))]
    public void No_value_contains_the_former_name(string relativePath)
    {
        var offending = Values(relativePath)
            .Where(entry => entry.Value.Contains("pacelog", StringComparison.OrdinalIgnoreCase))
            .Select(entry => entry.Key);

        Assert.Empty(offending);
    }

    [Theory]
    [MemberData(nameof(ResourceFiles))]
    public void The_product_name_is_only_written_in_lower_case(string relativePath)
    {
        var offending = Values(relativePath)
            .Where(entry => ProductName().Matches(entry.Value).Any(match =>
                match.Value != "neapnote" && !(match.Index == 0 && match.Value == "Neapnote" && IsSentenceStart(relativePath, entry.Key))))
            .Select(entry => entry.Key);

        Assert.Empty(offending);
    }

    [Theory]
    [InlineData("Strings.resx")]
    [InlineData("Strings.de.resx")]
    public void The_two_onboarding_texts_start_with_a_capital(string file)
    {
        var values = Values(Path.Combine("src", "Neapnote.Ui", "Resources", file));

        foreach (var key in SentenceStartKeys)
        {
            Assert.StartsWith("Neapnote ", values[key], StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The about page repeats the disclaimer without the no-warranty sentence that consent adds at its end, so the
    /// consent text starts with the about text; only the first letter differs, as there the name opens the sentence.
    /// </summary>
    [Theory]
    [InlineData("Strings.resx")]
    [InlineData("Strings.de.resx")]
    [InlineData("Strings.es.resx")]
    [InlineData("Strings.bs.resx")]
    public void The_about_disclaimer_is_the_start_of_the_consent_text(string file)
    {
        var values = Values(Path.Combine("src", "Neapnote.Ui", "Resources", file));
        var about = values["About_Disclaimer"];

        Assert.StartsWith("neapnote ", about, StringComparison.Ordinal);
        Assert.StartsWith("N" + about[1..], values["Onboarding_DisclaimerText"], StringComparison.Ordinal);
    }

    private static bool IsSentenceStart(string relativePath, string key) =>
        Path.GetFileName(relativePath).StartsWith("Strings", StringComparison.Ordinal) && SentenceStartKeys.Contains(key);

    [Fact]
    public void The_app_name_is_neapnote()
    {
        var values = Values(Path.Combine("src", "Neapnote.Ui", "Resources", "Strings.resx"));

        Assert.Equal("neapnote", values["App_Name"]);
    }

    private static Dictionary<string, string> Values(string relativePath) =>
        XDocument.Load(Path.Combine(RepositoryRoot(), relativePath))
            .Root!.Elements("data")
            .ToDictionary(
                data => (string)data.Attribute("name")!,
                data => (string?)data.Element("value") ?? string.Empty,
                StringComparer.Ordinal);

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Neapnote.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new FileNotFoundException("Neapnote.slnx");
    }

    [GeneratedRegex("neapnote", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ProductName();
}
