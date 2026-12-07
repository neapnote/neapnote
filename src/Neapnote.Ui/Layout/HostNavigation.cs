using Microsoft.Extensions.Logging;

namespace Neapnote.Ui.Layout;

/// <summary>
/// A page the host asks for from outside the Ui (Health Connect opens the app on its privacy page). The request stays
/// until <see cref="HostNavigationHost"/> takes it, so a cold start loses nothing.
/// </summary>
public sealed class HostNavigation
{
    private string? _pending;

    public event Action? Requested;

    /// <param name="route">An app route relative to the base, e.g. <c>settings/health/privacy</c>.</param>
    public void Request(string route)
    {
        Volatile.Write(ref _pending, route);
        Requested?.Invoke();
    }

    /// <summary>The pending route, cleared on reading; <c>null</c> without one.</summary>
    public string? Take() => Interlocked.Exchange(ref _pending, null);
}

internal static partial class HostNavigationLog
{
    [LoggerMessage(EventId = 6121, Level = LogLevel.Debug, Message = "Navigating on a request of the host.")]
    public static partial void Navigating(ILogger logger);
}
