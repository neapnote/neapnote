using Microsoft.JSInterop;
using Neapnote.Core.Backup;
using Neapnote.Core.Platform;

namespace Neapnote.DevHost.Platform;

/// <summary>Download, Web Share and the file dialog of the browser (files.js). Scoped: it needs the circuit.</summary>
internal sealed class BrowserFileShareService(IJSRuntime js) : IFileShareService
{
    public bool IsAvailable => true;

    public async Task<bool> SaveAsync(string fileName, byte[] content, CancellationToken cancellationToken = default)
    {
        Guard(fileName);
        await using var module = await ImportAsync(cancellationToken);
        return await module.InvokeAsync<bool>("save", cancellationToken, fileName, content);
    }

    public async Task ShareAsync(string fileName, byte[] content, CancellationToken cancellationToken = default)
    {
        Guard(fileName);
        await using var module = await ImportAsync(cancellationToken);
        await module.InvokeVoidAsync("share", cancellationToken, fileName, content);
    }

    public async Task<PickedFile?> PickAsync(CancellationToken cancellationToken = default)
    {
        await using var module = await ImportAsync(cancellationToken);
        var name = await module.InvokeAsync<string?>("pick", cancellationToken, BackupFormat.FileExtension);
        if (name is null)
        {
            return null;
        }

        // A stream, not a byte array: one interop message may be at most 32 KB (files.js).
        await using var file = await module.InvokeAsync<IJSStreamReference>("read", cancellationToken);
        await using var stream = await file.OpenReadStreamAsync(BackupFormat.MaxFileBytes, cancellationToken);
        var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        buffer.Position = 0;
        return new PickedFile(name, buffer);
    }

    private static void Guard(string fileName)
    {
        if (!ShareGuard.IsAllowed(fileName))
        {
            throw new ArgumentException("Only backup files may leave the app.", nameof(fileName));
        }
    }

    private ValueTask<IJSObjectReference> ImportAsync(CancellationToken cancellationToken) =>
        js.InvokeAsync<IJSObjectReference>("import", cancellationToken, "./js/files.js");
}
