using System.Runtime.CompilerServices;

namespace Neapnote.Data;

/// <summary>
/// <c>await ThreadPoolHop.Leave();</c> moves the rest of a method to the thread pool. SQLite works synchronously below
/// its async API, so without the hop a page waiting for a lock (or decrypting 700 entries) blocks the UI thread.
/// Only the caller's own <c>await</c> comes back to its context.
/// </summary>
internal readonly struct ThreadPoolHop : INotifyCompletion
{
    public static ThreadPoolHop Leave() => default;

    public ThreadPoolHop GetAwaiter() => this;

    /// <summary>Always hops, also on a pool thread: cheap, and the behavior stays the same everywhere.</summary>
    public bool IsCompleted => false;

    public void OnCompleted(Action continuation) =>
        ThreadPool.QueueUserWorkItem(static c => c(), continuation, preferLocal: false);

    public void GetResult()
    {
    }
}
