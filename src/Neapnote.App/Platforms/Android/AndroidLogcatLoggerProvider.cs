using Android.Util;
using Microsoft.Extensions.Logging;
using Neapnote.Data.Logging;

namespace Neapnote.App;

/// <summary>Writes to logcat through <see cref="LogLineFormatter"/>, so exceptions are reduced to their type here as well.</summary>
internal sealed class AndroidLogcatLoggerProvider : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new LogcatLogger(categoryName);

    public void Dispose()
    {
    }

    private sealed class LogcatLogger(string category) : ILogger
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

            var line = LogLineFormatter.Format(category, logLevel, eventId, formatter(state, null), exception);
            Android.Util.Log.WriteLine(Priority(logLevel), "neapnote", line);
        }

        private static LogPriority Priority(LogLevel level) => level switch
        {
            LogLevel.Trace => LogPriority.Verbose,
            LogLevel.Debug => LogPriority.Debug,
            LogLevel.Information => LogPriority.Info,
            LogLevel.Warning => LogPriority.Warn,
            LogLevel.Error => LogPriority.Error,
            _ => LogPriority.Assert,
        };
    }
}
