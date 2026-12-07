namespace Neapnote.Core.Platform;

/// <summary>
/// Keeps the screen on while something long runs in the foreground (restore, deleting the health values, the first
/// import), so the screen timeout does not send the app to the background halfway. Requests may overlap; the screen
/// may turn off again once every one of them has been disposed. Needs no permission.
/// </summary>
public interface IScreenAwake
{
    /// <summary>Keeps the screen on until the result is disposed. Disposing twice is harmless. Never throws.</summary>
    IDisposable KeepOn();
}

/// <summary>Default for hosts without a screen timeout of their own (the browser).</summary>
public sealed class NoScreenAwake : IScreenAwake
{
    public IDisposable KeepOn() => Released.Instance;

    private sealed class Released : IDisposable
    {
        public static readonly Released Instance = new();

        public void Dispose()
        {
        }
    }
}

/// <summary>
/// Counts overlapping <see cref="IScreenAwake.KeepOn"/> requests for a host: <paramref name="apply"/> gets
/// <c>true</c> when the first one starts and <c>false</c> when the last one ends.
/// </summary>
public sealed class ScreenAwakeCounter(Action<bool> apply)
{
    private readonly Lock _gate = new();
    private int _active;

    /// <summary>Requests not yet disposed.</summary>
    public int Active
    {
        get
        {
            lock (_gate)
            {
                return _active;
            }
        }
    }

    public IDisposable Acquire()
    {
        lock (_gate)
        {
            if (_active++ == 0)
            {
                apply(true);
            }
        }

        return new Request(this);
    }

    private void Release()
    {
        lock (_gate)
        {
            if (--_active == 0)
            {
                apply(false);
            }
        }
    }

    private sealed class Request(ScreenAwakeCounter owner) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Release();
            }
        }
    }
}
