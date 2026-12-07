namespace Neapnote.Core.Platform;

/// <summary>
/// The project's website and mail address. They are the only places a link in the app leads to; the browser or the
/// mail app opens them, the app itself loads nothing. The website has every page in English and, under <c>/de/</c>,
/// in German.
/// </summary>
public static class ProjectSite
{
    public const string Host = "neapnote.github.io";

    public const string Email = "neapnote@proton.me";

    /// <summary>The pages the app names, each in both languages.</summary>
    public static readonly IReadOnlyList<string> Pages = ["privacy", "disclosure", "statistics", "security"];

    /// <summary>The web address of a shown address such as <c>neapnote.github.io/de/privacy</c>.</summary>
    public static Uri WebAddress(string shown) => new("https://" + (shown == Host ? Host + "/" : shown));

    public static Uri MailAddress { get; } = new("mailto:" + Email);
}
