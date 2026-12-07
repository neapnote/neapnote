namespace Neapnote.Core.Settings;

/// <summary>
/// The rules for the own picture: how large it is stored and what counts as a valid one. The hosts decode and scale
/// with their own means (Android.Graphics, the browser canvas) and follow these numbers.
/// </summary>
public static class WallpaperImage
{
    /// <summary>The shorter edge after scaling: sharp on a 1080 px wide phone.</summary>
    public const int MaxShortEdge = 1080;

    /// <summary>The longer edge after scaling: covers a 1080 × 2400 display.</summary>
    public const int MaxLongEdge = 2400;

    /// <summary>The largest picture file that is read at all; anything above is refused before decoding.</summary>
    public const int MaxSourceBytes = 40 * 1024 * 1024;

    /// <summary>The largest JPEG that is stored; a scaled picture stays far below.</summary>
    public const int MaxStoredBytes = 3 * 1024 * 1024;

    /// <summary>The JPEG quality the hosts encode with.</summary>
    public const int JpegQuality = 85;

    /// <summary>
    /// The size to store: the original if it fits, otherwise scaled down evenly until both edges fit. Never scales up.
    /// </summary>
    public static (int Width, int Height) TargetSize(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        var shortEdge = Math.Min(width, height);
        var longEdge = Math.Max(width, height);
        var scale = Math.Min(1.0, Math.Min(MaxShortEdge / (double)shortEdge, MaxLongEdge / (double)longEdge));
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    /// <summary>
    /// The largest power of two to decode with (Android's <c>inSampleSize</c>) that still leaves at least the target
    /// size, so that a 50-megapixel photo never has to fit into memory whole.
    /// </summary>
    public static int SampleSize(int width, int height)
    {
        var (targetWidth, targetHeight) = TargetSize(width, height);
        var sample = 1;
        while (width / (sample * 2) >= targetWidth && height / (sample * 2) >= targetHeight)
        {
            sample *= 2;
        }

        return sample;
    }

    /// <summary>Whether the bytes start like a JPEG file and are not too large to store.</summary>
    public static bool IsStorable(ReadOnlySpan<byte> jpeg) =>
        jpeg.Length is > 3 and <= MaxStoredBytes && jpeg[0] == 0xFF && jpeg[1] == 0xD8 && jpeg[2] == 0xFF;
}
