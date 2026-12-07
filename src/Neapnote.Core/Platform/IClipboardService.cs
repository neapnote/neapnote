namespace Neapnote.Core.Platform;

/// <summary>
/// Copies a sensitive text (the suggested backup passphrase) on an explicit tap, never on its own.
/// Implementations mark the clip as sensitive where the platform supports it and clear it after
/// <see cref="SensitiveClearAfter"/>, but only while the clipboard still holds this clip. The text is never logged.
/// </summary>
public interface IClipboardService
{
    /// <summary>How long a sensitive clip stays on the clipboard.</summary>
    static readonly TimeSpan SensitiveClearAfter = TimeSpan.FromSeconds(60);

    bool IsSupported { get; }

    /// <summary>Returns <c>false</c> when the platform refused the copy.</summary>
    Task<bool> CopySensitiveAsync(string text, CancellationToken cancellationToken = default);

    /// <summary>Copies a public text (a project address) that may stay; returns <c>false</c> when refused.</summary>
    Task<bool> CopyAsync(string text, CancellationToken cancellationToken = default);
}

/// <summary>Default for hosts without a clipboard: the copy button stays hidden.</summary>
public sealed class NoClipboardService : IClipboardService
{
    public bool IsSupported => false;

    public Task<bool> CopySensitiveAsync(string text, CancellationToken cancellationToken = default) => Task.FromResult(false);

    public Task<bool> CopyAsync(string text, CancellationToken cancellationToken = default) => Task.FromResult(false);
}
