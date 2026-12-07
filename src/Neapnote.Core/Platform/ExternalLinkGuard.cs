namespace Neapnote.Core.Platform;

/// <summary>
/// The closed list of addresses a link may open: the start page, every page of <see cref="ProjectSite.Pages"/> in both
/// languages, and the mail address. An address passes only when it is spelled exactly like one of them, so no
/// pattern can be stretched to another host, path, query or recipient.
/// </summary>
public static class ExternalLinkGuard
{
    private static readonly HashSet<string> Allowed = Build();

    public static bool IsAllowed(Uri? address) =>
        address is { IsAbsoluteUri: true }
        && Allowed.Contains(address.OriginalString)
        && string.Equals(address.AbsoluteUri, address.OriginalString, StringComparison.Ordinal);

    public static bool IsMail(Uri address) => address.Scheme == Uri.UriSchemeMailto;

    private static HashSet<string> Build()
    {
        var site = "https://" + ProjectSite.Host + "/";
        var allowed = new HashSet<string>(StringComparer.Ordinal) { site, ProjectSite.MailAddress.OriginalString };
        foreach (var page in ProjectSite.Pages)
        {
            allowed.Add(site + page);
            allowed.Add(site + "de/" + page);
        }

        return allowed;
    }
}
