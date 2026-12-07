using Neapnote.Core.Storage;

namespace Neapnote.Ui.Tests;

internal sealed class FakeStorageRecovery : IStorageRecovery
{
    public int StartFreshCalls { get; private set; }

    public int SetAsideCalls { get; private set; }

    public Exception? FailWith { get; set; }

    public Action? OnStartFresh { get; set; }

    public Action? OnSetAside { get; set; }

    public Task StartFreshAfterKeyMismatchAsync(CancellationToken cancellationToken = default)
    {
        StartFreshCalls++;
        if (FailWith is not null)
        {
            return Task.FromException(FailWith);
        }

        OnStartFresh?.Invoke();
        return Task.CompletedTask;
    }

    public Task<int> SetAsideUnreadableSettingsAsync(CancellationToken cancellationToken = default)
    {
        SetAsideCalls++;
        if (FailWith is not null)
        {
            return Task.FromException<int>(FailWith);
        }

        OnSetAside?.Invoke();
        return Task.FromResult(1);
    }
}
