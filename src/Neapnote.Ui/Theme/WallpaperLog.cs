using Microsoft.Extensions.Logging;

namespace Neapnote.Ui.Theme;

/// <summary>Only error types: never the picture, its size or anything about the file.</summary>
internal static partial class WallpaperLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the own wallpaper failed with {ErrorType}.")]
    public static partial void LoadFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Choosing an own wallpaper failed with {ErrorType}.")]
    public static partial void PickFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Removing the own wallpaper failed with {ErrorType}.")]
    public static partial void RemoveFailed(ILogger logger, string errorType);
}
