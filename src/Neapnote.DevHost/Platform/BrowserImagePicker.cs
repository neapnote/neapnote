using Microsoft.JSInterop;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;

namespace Neapnote.DevHost.Platform;

/// <summary>The file dialog of the browser; the scaling happens in a canvas (imagepicker.js). Scoped: it needs the circuit.</summary>
internal sealed class BrowserImagePicker(IJSRuntime js) : IImagePickerService
{
    public bool IsAvailable => true;

    public async Task<byte[]?> PickAsync(CancellationToken cancellationToken = default)
    {
        await using var module = await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, "./js/imagepicker.js");
        IJSStreamReference? picture;
        try
        {
            picture = await module.InvokeAsync<IJSStreamReference?>(
                "pick", cancellationToken, WallpaperImage.MaxShortEdge, WallpaperImage.MaxLongEdge, WallpaperImage.JpegQuality);
        }
        catch (JSException)
        {
            throw new ImageUnreadableException("The browser could not read the file as a picture.");
        }

        if (picture is null)
        {
            return null;
        }

        await using (picture)
        {
            await using var stream = await picture.OpenReadStreamAsync(WallpaperImage.MaxStoredBytes, cancellationToken);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken);
            return buffer.ToArray();
        }
    }
}
