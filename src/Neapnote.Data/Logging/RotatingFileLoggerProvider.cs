using Microsoft.Extensions.Logging;

namespace Neapnote.Data.Logging;

/// <summary>Writes log lines to a <see cref="RotatingLogFile"/>. The minimum level comes from the host's filters.</summary>
public sealed class RotatingFileLoggerProvider(RotatingLogFile file, Func<DateTimeOffset> utcNow) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new FileLogger(categoryName, file, utcNow);

    public void Dispose()
    {
    }

    private sealed class FileLogger(string category, RotatingLogFile file, Func<DateTimeOffset> utcNow) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            // The formatter gets no exception: only its type name is written (LogLineFormatter).
            file.Append(LogLineFormatter.FormatWithTime(utcNow(), category, logLevel, eventId,
                formatter(state, null), exception));
        }
    }
}
