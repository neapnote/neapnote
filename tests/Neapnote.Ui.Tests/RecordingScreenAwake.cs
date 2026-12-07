using Neapnote.Core.Platform;

namespace Neapnote.Ui.Tests;

/// <summary>Counts "keep the screen on" requests like a host: how many are open now, and how many there were.</summary>
internal sealed class RecordingScreenAwake : IScreenAwake
{
    private readonly ScreenAwakeCounter _counter = new(_ => { });
    private int _requests;

    /// <summary>Requests not yet disposed.</summary>
    public int Active => _counter.Active;

    /// <summary>All requests so far.</summary>
    public int Requests => Volatile.Read(ref _requests);

    public IDisposable KeepOn()
    {
        Interlocked.Increment(ref _requests);
        return _counter.Acquire();
    }
}
