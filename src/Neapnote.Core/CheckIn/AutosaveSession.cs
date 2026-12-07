using Neapnote.Core.Entries;

namespace Neapnote.Core.CheckIn;

public enum AutosaveState
{
    /// <summary>Nothing queued yet.</summary>
    Idle,

    /// <summary>A change waits for the debounce delay.</summary>
    Pending,

    Saving,
    Saved,
    Failed,
}

/// <summary>
/// Debounced autosave of one card. Rapid changes collapse into one save of the latest payload; saves never overlap.
/// A failed payload is kept for <see cref="RetryAsync"/> until a newer change replaces it.
/// </summary>
public sealed class AutosaveSession : IAsyncDisposable
{
    public static readonly TimeSpan DefaultDelay = TimeSpan.FromMilliseconds(500);

    private readonly Func<ModulePayload, CancellationToken, Task> _save;
    private readonly TimeSpan _delay;
    private readonly Func<TimeSpan, CancellationToken, Task> _wait;
    private readonly SemaphoreSlim _saving = new(1, 1);
    private readonly object _lock = new();
    private ModulePayload? _pending;
    private ModulePayload? _failed;
    private CancellationTokenSource? _delayCts;
    private bool _disposed;

    public AutosaveSession(
        Func<ModulePayload, CancellationToken, Task> save,
        TimeSpan? delay = null,
        Func<TimeSpan, CancellationToken, Task>? wait = null)
    {
        _save = save;
        _delay = delay ?? DefaultDelay;
        _wait = wait ?? Task.Delay;
    }

    public AutosaveState State { get; private set; }

    /// <summary>Type name of the last save failure, safe to log; null while the last save succeeded.</summary>
    public string? LastErrorType { get; private set; }

    public event Action? StateChanged;

    /// <summary>Replaces any queued payload and restarts the delay.</summary>
    public void Queue(ModulePayload payload)
    {
        CancellationToken token;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _pending = payload;
            _failed = null;
            _delayCts?.Cancel();
            _delayCts = new CancellationTokenSource();
            token = _delayCts.Token;
        }

        SetState(AutosaveState.Pending);
        _ = SaveAfterDelayAsync(token);
    }

    /// <summary>Saves a queued payload now; completes when it has been written (or has failed).</summary>
    public async Task FlushAsync()
    {
        lock (_lock)
        {
            _delayCts?.Cancel();
        }

        await SavePendingAsync();
    }

    /// <summary>Tries the payload that failed last again.</summary>
    public Task RetryAsync()
    {
        lock (_lock)
        {
            if (_failed is null || _pending is not null)
            {
                return Task.CompletedTask;
            }

            _pending = _failed;
            _failed = null;
        }

        return FlushAsync();
    }

    /// <summary>
    /// Saves a queued change now (after a save that is already running) and ignores every later change. Used before a
    /// restore replaces all data: what was typed is in the safety copy, and nothing lands on the restored data
    /// afterwards. Returns the error type when that last save failed, otherwise <c>null</c>; never throws.
    /// </summary>
    public async Task<string?> CloseAsync()
    {
        lock (_lock)
        {
            _disposed = true;
            _delayCts?.Cancel();
        }

        await SavePendingAsync();
        return State == AutosaveState.Failed ? LastErrorType : null;
    }

    public async ValueTask DisposeAsync()
    {
        await FlushAsync();
        lock (_lock)
        {
            _disposed = true;
            _delayCts?.Dispose();
            _delayCts = null;
        }
    }

    private async Task SaveAfterDelayAsync(CancellationToken token)
    {
        try
        {
            await _wait(_delay, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!token.IsCancellationRequested)
        {
            await SavePendingAsync();
        }
    }

    private async Task SavePendingAsync()
    {
        await _saving.WaitAsync();
        try
        {
            ModulePayload? payload;
            lock (_lock)
            {
                payload = _pending;
                _pending = null;
            }

            if (payload is null)
            {
                return;
            }

            SetState(AutosaveState.Saving);
            try
            {
                await _save(payload, CancellationToken.None);
                LastErrorType = null;
                SetState(HasPending() ? AutosaveState.Pending : AutosaveState.Saved);
            }
            catch (Exception ex)
            {
                // Only the type is kept: messages of storage errors must not leak health data.
                LastErrorType = ex.GetType().Name;
                lock (_lock)
                {
                    _failed = _pending is null ? payload : null;
                }

                SetState(HasPending() ? AutosaveState.Pending : AutosaveState.Failed);
            }
        }
        finally
        {
            _saving.Release();
        }
    }

    private bool HasPending()
    {
        lock (_lock)
        {
            return _pending is not null;
        }
    }

    private void SetState(AutosaveState state)
    {
        State = state;
        StateChanged?.Invoke();
    }
}
