using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Neapnote.Core.Modules;
using Neapnote.Ui.Localization;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Tests;

public partial class ResourceTests
{
    private static readonly ResourceManager Resources = new(typeof(Strings).FullName!, typeof(Strings).Assembly);

    public static TheoryData<string> TranslatedCultures => new(UiCultures.Supported.Skip(1));

    [Fact]
    public void Default_culture_is_the_first_supported_one()
    {
        Assert.Equal(UiCultures.Default, UiCultures.Supported[0]);
    }

    [Theory]
    [MemberData(nameof(TranslatedCultures))]
    public void Translations_have_exactly_the_default_keys(string culture)
    {
        var expected = Entries(CultureInfo.InvariantCulture).Keys.Order(StringComparer.Ordinal);
        var actual = Entries(CultureInfo.GetCultureInfo(culture)).Keys.Order(StringComparer.Ordinal);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [MemberData(nameof(TranslatedCultures))]
    public void Translations_keep_the_placeholders(string culture)
    {
        var defaults = Entries(CultureInfo.InvariantCulture);
        var translated = Entries(CultureInfo.GetCultureInfo(culture));

        Assert.All(translated, entry =>
            Assert.Equal(Placeholders(defaults[entry.Key]), Placeholders(entry.Value)));
    }

    /// <summary>Keys whose no-break spaces may differ from German, each with the reason. Empty so far.</summary>
    private static readonly IReadOnlyDictionary<string, string> NoBreakExceptions = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// A no-break space keeps a number with its unit ("61 %"); a script that writes the files can
    /// lose it without a visible change. Every language has as many per key as German.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllCultures))]
    public void Translations_keep_the_no_break_spaces_of_german(string culture)
    {
        var german = Entries(CultureInfo.GetCultureInfo("de"));
        var entries = Entries(culture == UiCultures.Default ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture));

        var offenders = entries
            .Where(e => !NoBreakExceptions.ContainsKey(e.Key) && NoBreaks(e.Value) != NoBreaks(german[e.Key]))
            .Select(e => e.Key)
            .ToList();

        Assert.Contains(german.Values, v => NoBreaks(v) > 0);
        Assert.Empty(offenders);
    }

    private static int NoBreaks(string value) => value.Count(c => c is '\u00A0' or '\u202F');

    [Fact]
    public void Every_satellite_assembly_belongs_to_a_supported_culture()
    {
        var satellites = Directory
            .EnumerateFiles(AppContext.BaseDirectory, "Neapnote.Ui.resources.dll", SearchOption.AllDirectories)
            .Select(path => Path.GetFileName(Path.GetDirectoryName(path))!)
            .Order();

        Assert.Equal(UiCultures.Supported.Skip(1).Order(), satellites);
    }

    [Fact]
    public void Values_are_not_empty()
    {
        var cultures = UiCultures.Supported.Skip(1).Select(CultureInfo.GetCultureInfo).Prepend(CultureInfo.InvariantCulture);

        Assert.All(cultures, culture =>
            Assert.All(Entries(culture), entry => Assert.False(string.IsNullOrWhiteSpace(entry.Value), entry.Key)));
    }

    public static TheoryData<string> AllCultures => new(UiCultures.Supported);

    /// <summary>A broken plural part must fail here, not show up as odd text in the app.</summary>
    [Theory]
    [MemberData(nameof(AllCultures))]
    public void Plural_parts_have_one_form_per_category_of_the_language(string culture)
    {
        var info = CultureInfo.GetCultureInfo(culture);
        var entries = Entries(culture == UiCultures.Default ? CultureInfo.InvariantCulture : info);

        var broken = entries
            .Where(e => PluralPartPattern().Matches(e.Value).Any(m =>
            {
                try
                {
                    PluralFormat.Forms(m.Groups[1].Value, info);
                    return false;
                }
                catch (FormatException)
                {
                    return true;
                }
            }) || (e.Value.Contains(":plural", StringComparison.Ordinal) && PluralPartPattern().Matches(e.Value).Count
                != Regex.Matches(e.Value, ":plural", RegexOptions.None).Count))
            .Select(e => e.Key)
            .ToList();

        Assert.Empty(broken);
    }

    [Fact]
    public void Keys_follow_the_area_element_convention()
    {
        Assert.All(Entries(CultureInfo.InvariantCulture).Keys, key => Assert.Matches(KeyPattern(), key));
    }

    [Fact]
    public void Every_module_catalog_label_exists()
    {
        var keys = Entries(CultureInfo.InvariantCulture).Keys;

        var missing = CatalogLabelKeys().Where(k => !keys.Contains(k)).ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void Every_body_region_and_map_view_has_a_label()
    {
        var keys = Entries(CultureInfo.InvariantCulture).Keys;
        var expected = BodyRegions.All.Select(r => r.LabelKey)
            .Concat(new[] { BodyViews.Front, BodyViews.Back }.Select(v => $"BodyMap_{v}"))
            .Concat(Enum.GetNames<BodySide>().Select(s => $"BodyMap_Side{s}Short"));

        Assert.All(expected, key => Assert.Contains(key, keys));
    }

    [Fact]
    public void Every_detail_level_and_intensity_band_has_a_label()
    {
        var keys = Entries(CultureInfo.InvariantCulture).Keys;
        var expected = Enum.GetNames<DetailLevel>().Select(n => $"DetailLevel_{n}")
            .Concat(Enum.GetNames<IntensityBand>().Select(n => $"Intensity_{n}"));

        Assert.All(expected, key => Assert.Contains(key, keys));
    }

    [Fact]
    public void Every_language_theme_and_font_has_a_label()
    {
        var keys = Entries(CultureInfo.InvariantCulture).Keys;
        var expected = UiCultures.Supported.Select(UiCultures.LanguageKey)
            .Concat(Enum.GetNames<Neapnote.Core.Settings.ThemeChoice>().Select(n => $"Theme_{n}"))
            .Concat(Enum.GetNames<Neapnote.Core.Settings.FontChoice>().SelectMany(n => new[] { $"Font_{n}", $"FontNote_{n}" }));

        Assert.All(expected, key => Assert.Contains(key, keys));
    }

    [Theory]
    [InlineData("en", "Sleep")]
    [InlineData("de", "Schlaf")]
    [InlineData("de-AT", "Schlaf")]
    [InlineData("fr", "Sleep")]
    public void Localizer_resolves_the_current_ui_culture(string culture, string expected)
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Options.Create(new LocalizationOptions()), NullLoggerFactory.Instance);
        var localizer = factory.Create(typeof(Strings));
        var previous = CultureInfo.CurrentUICulture;

        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var text = localizer["Module_Sleep"];

            Assert.False(text.ResourceNotFound);
            Assert.Equal(expected, text.Value);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private static Dictionary<string, string> Entries(CultureInfo culture)
    {
        var set = Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)
            ?? throw new InvalidOperationException($"No resources for culture '{culture.Name}'.");

        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
    }

    private static IEnumerable<string> CatalogLabelKeys() =>
        ModuleCatalog.All.SelectMany(m =>
            m.Fields
                .SelectMany(f => f.SubFields.Prepend(f))
                .SelectMany(f => f.Options.Select(o => o.LabelKey).Prepend(f.LabelKey))
                .Prepend(m.LabelKey))
            .Distinct();

    // A plural part ({0:plural:# day|# days}) stands for its argument like a plain {0}.
    private static List<string> Placeholders(string value) =>
        PlaceholderPattern().Matches(value)
            .Select(m => m.Value.Contains(":" + PluralFormat.Prefix, StringComparison.Ordinal) ? m.Value[..m.Value.IndexOf(':')] + "}" : m.Value)
            .Order(StringComparer.Ordinal).ToList();

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*_[A-Z][A-Za-z0-9]*$")]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"\{\d+:plural:([^}]*)\}")]
    private static partial Regex PluralPartPattern();

    [GeneratedRegex(@"\{\d+(:[^}]*)?\}")]
    private static partial Regex PlaceholderPattern();
}
