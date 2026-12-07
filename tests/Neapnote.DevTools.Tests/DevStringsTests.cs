using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using Neapnote.DevTools.Resources;

namespace Neapnote.DevTools.Tests;

public partial class DevStringsTests
{
    private static Dictionary<string, string> Load(CultureInfo culture)
    {
        var manager = new ResourceManager(typeof(DevStrings).FullName!, typeof(DevStrings).Assembly);
        var set = manager.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!;
        return set.Cast<System.Collections.DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
    }

    [Fact]
    public void English_and_German_have_the_same_keys_with_the_same_placeholders()
    {
        var en = Load(CultureInfo.InvariantCulture);
        var de = Load(CultureInfo.GetCultureInfo("de"));

        Assert.NotEmpty(en);
        Assert.Equal(en.Keys.Order(), de.Keys.Order());
        foreach (var key in en.Keys)
        {
            Assert.False(string.IsNullOrWhiteSpace(en[key]), key);
            Assert.False(string.IsNullOrWhiteSpace(de[key]), key);
            Assert.Equal(Placeholders(en[key]), Placeholders(de[key]));
            Assert.Matches(@"^[A-Z][A-Za-z0-9]*_[A-Z][A-Za-z0-9]*$", key);
        }
    }

    private static string Placeholders(string text) =>
        string.Join(",", PlaceholderPattern().Matches(text).Select(m => m.Value).Order());

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex PlaceholderPattern();
}
