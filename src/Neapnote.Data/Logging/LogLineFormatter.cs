using Microsoft.Extensions.Logging;

namespace Neapnote.Data.Logging;

/// <summary>
/// The only way log text is written to a file or to logcat: a message is one line, and an
/// exception that reaches a provider anyway (e.g. from the framework) is reduced to its type name, because
/// messages and inner exceptions can carry data fragments.
/// </summary>
public static class LogLineFormatter
{
    public static string Format(string category, LogLevel level, EventId eventId, string message, Exception? exception) =>
        $"{LevelName(level)} {category} [{eventId.Id}] {OneLine(message)}{ExceptionType(exception)}";

    public static string FormatWithTime(DateTimeOffset utcNow, string category, LogLevel level, EventId eventId,
        string message, Exception? exception) =>
        $"{utcNow.ToUniversalTime():yyyy-MM-ddTHH:mm:ss.fffZ} {Format(category, level, eventId, message, exception)}";

    private static string ExceptionType(Exception? exception) =>
        exception is null ? "" : $" [{exception.GetType().FullName}]";

    private static string OneLine(string text) =>
        text.Contains('\n') || text.Contains('\r') ? text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ') : text;

    private static string LevelName(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRACE",
        LogLevel.Debug => "DEBUG",
        LogLevel.Information => "INFO ",
        LogLevel.Warning => "WARN ",
        LogLevel.Error => "ERROR",
        LogLevel.Critical => "CRIT ",
        _ => "?    ",
    };
}
