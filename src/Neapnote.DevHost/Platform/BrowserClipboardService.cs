using Microsoft.JSInterop;
using Neapnote.Core.Platform;

namespace Neapnote.DevHost.Platform;

/// <summary>
/// <c>navigator.clipboard</c> (clipboard.js). Browsers have no "sensitive" flag; clearing works as on Android. A public
/// text is copied as it is and stays.
/// </summary>
internal sealed class BrowserClipboardService(IJSRuntime js) : IClipboardService
{
    public bool IsSupported => true;

    public async Task<bool> CopySensitiveAsync(string text, CancellationToken cancellationToken = default)
    {
        await using var module = await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, "./js/clipboard.js");
        return await module.InvokeAsync<bool>("copySensitive", cancellationToken, text,
            (int)IClipboardService.SensitiveClearAfter.TotalMilliseconds);
    }

    public async Task<bool> CopyAsync(string text, CancellationToken cancellationToken = default)
    {
        await using var module = await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, "./js/clipboard.js");
        return await module.InvokeAsync<bool>("copy", cancellationToken, text);
    }
}
