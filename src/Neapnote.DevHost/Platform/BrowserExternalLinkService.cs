using Microsoft.JSInterop;
using Neapnote.Core.Platform;

namespace Neapnote.DevHost.Platform;

/// <summary>
/// Opens a project address in a new browser tab (links.js), after the same check as on Android. A browser does not
/// report whether the tab opened, so this always counts as opened.
/// </summary>
internal sealed class BrowserExternalLinkService(IJSRuntime js) : IExternalLinkService
{
    public bool IsAvailable => true;

    public async Task<bool> OpenAsync(Uri address, CancellationToken cancellationToken = default)
    {
        if (!ExternalLinkGuard.IsAllowed(address))
        {
            return false;
        }

        await using var module = await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, "./js/links.js");
        await module.InvokeVoidAsync("open", cancellationToken, address.OriginalString);
        return true;
    }
}
