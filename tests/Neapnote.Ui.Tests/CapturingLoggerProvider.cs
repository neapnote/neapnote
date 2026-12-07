using Microsoft.Extensions.Logging;

namespace Neapnote.Ui.Tests;

internal sealed record CapturedLog(string Message, IReadOnlyList<string?> Values, Exception? Exception);

/// <summary>Keeps every log entry, with all levels active, so tests can check what reaches the log.</summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly List<CapturedLog> _entries = [];

    public IReadOnlyList<CapturedLog> Entries
    {
        get
        {
            lock (_entries)
            {
                return [.. _entries];
            }
        }
    }

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(_entries);

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(List<CapturedLog> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            IReadOnlyList<string?> values = state is IEnumerable<KeyValuePair<string, object?>> pairs
                ? [.. pairs.Select(p => p.Value?.ToString())]
                : [state?.ToString()];
            lock (entries)
            {
                entries.Add(new CapturedLog(formatter(state, exception), values, exception));
            }
        }
    }
}
