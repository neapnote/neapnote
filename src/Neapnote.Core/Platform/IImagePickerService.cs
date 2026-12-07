namespace Neapnote.Core.Platform;

/// <summary>
/// Lets the person choose a picture from the gallery or files, for the own wallpaper. The host scales it to
/// <see cref="Settings.WallpaperImage.TargetSize"/>, turns it upright and encodes a JPEG, all in memory: the picture
/// is never written to a cache or temp file.
/// </summary>
public interface IImagePickerService
{
    bool IsAvailable { get; }

    /// <summary>The scaled JPEG, or <c>null</c> when the person cancels.</summary>
    /// <exception cref="ImageUnreadableException">The file is not a picture the host can read, or too large.</exception>
    Task<byte[]?> PickAsync(CancellationToken cancellationToken = default);
}

/// <summary>The chosen file could not be turned into a wallpaper. The message never names the file.</summary>
public sealed class ImageUnreadableException(string message) : Exception(message);

/// <summary>Default for hosts without a picker.</summary>
public sealed class NoImagePicker : IImagePickerService
{
    public bool IsAvailable => false;

    public Task<byte[]?> PickAsync(CancellationToken cancellationToken = default) => Task.FromResult<byte[]?>(null);
}
