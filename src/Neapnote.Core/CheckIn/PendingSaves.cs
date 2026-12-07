namespace Neapnote.Core.CheckIn;

/// <summary>
/// The autosave sessions that are open right now (one per visible card or editor). Export saves what is still waiting
/// so that the file contains it; replacing all data saves it and closes the sessions, so that it is in the safety copy
/// and nothing typed before the restore overwrites the restored data afterwards.
/// </summary>
public sealed class PendingSaves
{
    private readonly object _lock = new();
    private readonly HashSet<AutosaveSession> _sessions = [];

    /// <summary>Tracks <paramref name="session"/> until the returned handle is disposed.</summary>
    public IDisposable Track(AutosaveSession session)
    {
        lock (_lock)
        {
            _sessions.Add(session);
        }

        return new Registration(this, session);
    }

    /// <summary>Saves every waiting change now.</summary>
    public Task FlushAllAsync() => Task.WhenAll(Snapshot().Select(s => s.FlushAsync()));

    /// <summary>
    /// Saves every waiting change and closes the sessions (<see cref="AutosaveSession.CloseAsync"/>). Returns the error
    /// types of the saves that failed; never throws.
    /// </summary>
    public async Task<IReadOnlyList<string>> FlushAndCloseAllAsync()
    {
        var errors = await Task.WhenAll(Snapshot().Select(s => s.CloseAsync()));
        return [.. errors.OfType<string>()];
    }

    private AutosaveSession[] Snapshot()
    {
        lock (_lock)
        {
            return [.. _sessions];
        }
    }

    private sealed class Registration(PendingSaves owner, AutosaveSession session) : IDisposable
    {
        public void Dispose()
        {
            lock (owner._lock)
            {
                owner._sessions.Remove(session);
            }
        }
    }
}
