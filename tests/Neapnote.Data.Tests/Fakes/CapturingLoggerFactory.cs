using Microsoft.Extensions.Logging;

namespace Neapnote.Data.Tests.Fakes;

public sealed record CapturedLog(
    string Category, LogLevel Level, EventId EventId, string Message, IReadOnlyList<string?> StateValues,
    Exception? Exception);

/// <summary>Records every log call at every level, including the raw state values.</summary>
public sealed class CapturingLoggerFactory : ILoggerFactory
{
    private readonly List<CapturedLog> _logs = [];

    public IReadOnlyList<CapturedLog> Logs
    {
        get
        {
            lock (_logs)
            {
                return [.. _logs];
            }
        }
    }

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, this);

    public void AddProvider(ILoggerProvider provider)
    {
    }

    public void Dispose()
    {
    }

    private void Add(CapturedLog log)
    {
        lock (_logs)
        {
            _logs.Add(log);
        }
    }

    private sealed class CapturingLogger(string category, CapturingLoggerFactory owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var values = state is IEnumerable<KeyValuePair<string, object?>> pairs
                ? pairs.Select(p => p.Value?.ToString()).ToList()
                : [state?.ToString()];
            owner.Add(new CapturedLog(category, logLevel, eventId, formatter(state, exception), values, exception));
        }
    }
}
