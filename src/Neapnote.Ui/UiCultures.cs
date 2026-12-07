using System.Globalization;

namespace Neapnote.Ui;

public static class UiCultures
{
    /// <summary>The fallback culture, backed by <c>Strings.resx</c>.</summary>
    public const string Default = "en";

    /// <summary>The main languages, written and checked by hand; shown first in the language choice.</summary>
    public static readonly IReadOnlyList<string> Primary = [Default, "de"];

    /// <summary>Machine-translated, not yet reviewed (TRANSLATIONS.md); an open group below the main languages.</summary>
    public static readonly IReadOnlyList<string> MachineTranslated = ["es", "bs"];

    /// <summary>All cultures with a complete <c>Strings.&lt;culture&gt;.resx</c>, the default first.</summary>
    public static readonly IReadOnlyList<string> Supported = [.. Primary, .. MachineTranslated];

    /// <summary>
    /// Languages that the BKS translation (<c>bs</c>, Latin script, ijekavian) stands for: Bosnian, Croatian, Serbian
    /// in either script, Serbo-Croatian and Montenegrin.
    /// </summary>
    private static readonly IReadOnlySet<string> Bks = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "bs", "hr", "sr", "sh", "cnr" };

    /// <summary>
    /// The culture to show: the stored choice if it is supported, otherwise the system language if it is
    /// supported, otherwise <see cref="Default"/>. Regional variants (<c>de-AT</c>, <c>es-MX</c>) map to their language;
    /// <c>hr</c>, <c>sr</c> (also Cyrillic), <c>sh</c> and <c>cnr</c> map to <c>bs</c>.
    /// </summary>
    public static CultureInfo Resolve(string? stored, CultureInfo system)
    {
        var name = Match(stored) ?? Match(system.Name) ?? Default;
        return CultureInfo.GetCultureInfo(name);
    }

    /// <summary>The resource key of a culture's own name, e.g. <c>Language_De</c>.</summary>
    public static string LanguageKey(string culture) => $"Language_{char.ToUpperInvariant(culture[0])}{culture[1..]}";

    private static string? Match(string? culture)
    {
        if (string.IsNullOrWhiteSpace(culture))
        {
            return null;
        }

        var language = culture.Split('-', '_')[0];
        if (Bks.Contains(language))
        {
            return "bs";
        }

        return Supported.FirstOrDefault(s => string.Equals(s, language, StringComparison.OrdinalIgnoreCase));
    }
}
