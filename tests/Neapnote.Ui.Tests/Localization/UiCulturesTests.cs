using System.Globalization;

namespace Neapnote.Ui.Tests.Localization;

public class UiCulturesTests
{
    [Theory]
    [InlineData("de", "en", "de")]
    [InlineData("en", "de-AT", "en")]
    [InlineData(null, "de-AT", "de")]
    [InlineData(null, "de", "de")]
    [InlineData(null, "fr-FR", "en")]
    [InlineData("fr", "de", "de")]
    [InlineData("", "", "en")]
    [InlineData(null, "es-MX", "es")]
    [InlineData(null, "es-ES", "es")]
    [InlineData(null, "hr-HR", "bs")]
    [InlineData(null, "bs-Latn-BA", "bs")]
    [InlineData(null, "sr-Latn-RS", "bs")]
    [InlineData(null, "sr-Cyrl-RS", "bs")]
    [InlineData(null, "sr", "bs")]
    [InlineData("hr", "en", "bs")]
    [InlineData("bs", "de", "bs")]
    [InlineData("es", "hr", "es")]
    public void Resolve_prefers_the_choice_then_the_system_then_the_default(string? stored, string system, string expected)
    {
        var resolved = UiCultures.Resolve(stored, CultureInfo.GetCultureInfo(system));

        Assert.Equal(expected, resolved.Name);
    }

    [Theory]
    [InlineData("en", "Language_En")]
    [InlineData("de", "Language_De")]
    [InlineData("es", "Language_Es")]
    [InlineData("bs", "Language_Bs")]
    public void Language_key_names_the_resource(string culture, string expected)
    {
        Assert.Equal(expected, UiCultures.LanguageKey(culture));
    }
}
