using Neapnote.Core.Platform;

namespace Neapnote.Ui.Links;

/// <summary>What happened on a tap on a project address.</summary>
public enum LinkOutcome
{
    Opened,

    /// <summary>No app could open it; the address is on the clipboard instead.</summary>
    Copied,

    /// <summary>No app could open it and copying was refused too.</summary>
    NotOpened,
}

/// <summary>
/// Opens a shown project address (<see cref="ProjectAddresses"/>) through <see cref="IExternalLinkService"/>. When no
/// app takes it, the address goes to the clipboard, because as a link it can hardly be selected and copied by hand.
/// </summary>
public sealed class LinkOpener(IExternalLinkService links, IClipboardService clipboard)
{
    public bool IsAvailable => links.IsAvailable;

    public static Uri AddressOf(string shown, bool mail) => mail ? ProjectSite.MailAddress : ProjectSite.WebAddress(shown);

    public async Task<LinkOutcome> OpenAsync(string shown, bool mail)
    {
        if (await links.OpenAsync(AddressOf(shown, mail)))
        {
            return LinkOutcome.Opened;
        }

        return clipboard.IsSupported && await clipboard.CopyAsync(shown) ? LinkOutcome.Copied : LinkOutcome.NotOpened;
    }
}
