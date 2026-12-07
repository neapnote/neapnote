using Microsoft.Extensions.Logging;

namespace Neapnote.Ui.Theme;

/// <summary>Only durations: never the chosen theme, font or anything about the picture.</summary>
internal static partial class AppearanceLog
{
    [LoggerMessage(Level = LogLevel.Debug,
        Message = "Theme host first pass: appearance {ApplyMs} ms, then picture {PictureMs} ms.")]
    public static partial void FirstApplied(ILogger logger, long applyMs, long pictureMs);
}
