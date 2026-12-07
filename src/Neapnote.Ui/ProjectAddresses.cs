using System.Globalization;
using Neapnote.Core.Platform;

namespace Neapnote.Ui;

/// <summary>
/// The project's addresses as they are shown, without the scheme. A tap opens them in the browser or the mail app
/// (<c>ExternalLink</c>); the app itself loads nothing. The website has its pages in English and, under
/// <c>/de/</c>, in German; every language but German gets the English page.
/// </summary>
public static class ProjectAddresses
{
    public const string Home = ProjectSite.Host;

    public const string Email = ProjectSite.Email;

    public static string Privacy(CultureInfo culture) => Page(culture, "privacy");

    public static string Disclosure(CultureInfo culture) => Page(culture, "disclosure");

    public static string Statistics(CultureInfo culture) => Page(culture, "statistics");

    public static string Security(CultureInfo culture) => Page(culture, "security");

    private static string Page(CultureInfo culture, string page) =>
        culture.TwoLetterISOLanguageName == "de" ? $"{Home}/de/{page}" : $"{Home}/{page}";
}
