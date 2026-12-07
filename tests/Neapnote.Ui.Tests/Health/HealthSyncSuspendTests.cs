using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Health;
using Neapnote.Core.Platform;
using Neapnote.Ui.Health;

namespace Neapnote.Ui.Tests.Health;

/// <summary>A restore pauses the sync, so a running import cannot write its old state over the restored one.</summary>
public class HealthSyncSuspendTests : UiTestContext
{
    private readonly FakeHealthSource _source = new();

    private async Task<HealthSyncCoordinator> CoordinatorAsync()
    {
        Services.AddSingleton<IHealthDataSource>(_source);
        _source.Granted.UnionWith(HealthKinds.All);
        await EnableHealthConnectAsync();
        await Settings.EnsureLoadedAsync();
        return Services.GetRequiredService<HealthSyncCoordinator>();
    }

    /// <summary>How long a suspension may take before the test fails instead of hanging.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static async Task Until(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for " + what);
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task Suspending_stops_a_running_sync_and_waits_for_its_end()
    {
        var coordinator = await CoordinatorAsync();
        _source.ReadGate = new TaskCompletionSource();
        var run = coordinator.RunAsync();
        await Until(() => _source.Reads > 0, "first read");

        var suspension = await coordinator.SuspendAsync().WaitAsync(Timeout);

        Assert.True(run.IsCompleted);
        Assert.False(coordinator.IsRunning);
        await suspension.DisposeAsync();
    }

    [Fact]
    public async Task Suspending_runs_no_code_of_the_stopped_sync_on_the_callers_thread()
    {
        // Cancelling inline would run the sync's own code inside the coordinator's lock, which can then change the
        // list of running syncs while it is being walked.
        var coordinator = await CoordinatorAsync();
        var stopped = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        _source.ReadCancelled = () => stopped.TrySetResult(Environment.CurrentManagedThreadId);
        _source.ReadGate = new TaskCompletionSource();
        var run = coordinator.RunAsync();
        await Until(() => _source.Reads > 0, "first read");

        var caller = Environment.CurrentManagedThreadId;
        var suspension = await coordinator.SuspendAsync().WaitAsync(Timeout);

        Assert.True(run.IsCompleted);
        Assert.NotEqual(caller, await stopped.Task.WaitAsync(Timeout));
        await suspension.DisposeAsync();
    }

    [Fact]
    public async Task Suspending_stops_a_running_sync_and_the_one_waiting_for_it()
    {
        var coordinator = await CoordinatorAsync();
        var started = 0;
        coordinator.Started += () => Interlocked.Increment(ref started);
        _source.ReadGate = new TaskCompletionSource();
        var first = coordinator.RunAsync();
        await Until(() => _source.Reads > 0, "first read");

        var second = coordinator.RunAsync();
        await Until(() => Volatile.Read(ref started) == 2, "second start");

        var suspension = await coordinator.SuspendAsync(syncAfterwards: false).WaitAsync(Timeout);
        var reads = _source.Reads;
        _source.ReadGate = null;
        await Task.Delay(50);

        Assert.True(first.IsCompleted);
        Assert.True(second.IsCompleted);
        Assert.Equal(reads, _source.Reads);
        Assert.False(coordinator.IsRunning);
        await suspension.DisposeAsync();
    }

    [Fact]
    public async Task It_runs_until_the_last_of_two_overlapping_runs_has_ended()
    {
        Services.AddSingleton<IHealthDataSource>(_source);
        // One kind with one page: the first run reads once, so the second gate holds only the second run.
        _source.Granted.Add(HealthDataKind.RestingHeartRate);
        await EnableHealthConnectAsync();
        await Settings.EnsureLoadedAsync();
        var coordinator = Services.GetRequiredService<HealthSyncCoordinator>();
        var started = 0;
        coordinator.Started += () => Interlocked.Increment(ref started);
        var firstGate = new TaskCompletionSource();
        _source.ReadGate = firstGate;
        var first = coordinator.RunAsync();
        await Until(() => _source.Reads > 0, "first read");

        var second = coordinator.RunAsync();
        await Until(() => Volatile.Read(ref started) == 2, "second start");

        var secondGate = new TaskCompletionSource();
        _source.ReadGate = secondGate;
        firstGate.SetResult();
        await first.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(second.IsCompleted);
        Assert.True(coordinator.IsRunning);

        secondGate.SetResult();
        await second.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(coordinator.IsRunning);
    }

    [Fact]
    public async Task No_run_starts_while_suspended_and_one_runs_afterwards()
    {
        var coordinator = await CoordinatorAsync();
        var started = 0;
        coordinator.Started += () => Interlocked.Increment(ref started);
        var suspension = await coordinator.SuspendAsync().WaitAsync(Timeout);

        Assert.Null(await coordinator.RunAsync());
        Assert.Equal(0, started);

        var completed = new TaskCompletionSource();
        coordinator.Completed += () => completed.TrySetResult();
        await suspension.DisposeAsync();
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(1, started);
    }

    [Fact]
    public async Task A_suspension_without_a_sync_afterwards_starts_no_run()
    {
        var coordinator = await CoordinatorAsync();
        var started = 0;
        coordinator.Started += () => Interlocked.Increment(ref started);
        var suspension = await coordinator.SuspendAsync(syncAfterwards: false).WaitAsync(Timeout);

        await suspension.DisposeAsync();
        await Task.Delay(50);

        Assert.Equal(0, started);
        Assert.NotNull(await coordinator.RunAsync());
    }

    [Fact]
    public async Task Disposing_twice_resumes_once()
    {
        var coordinator = await CoordinatorAsync();
        var outer = await coordinator.SuspendAsync().WaitAsync(Timeout);
        var inner = await coordinator.SuspendAsync().WaitAsync(Timeout);

        await inner.DisposeAsync();
        await inner.DisposeAsync();
        Assert.Null(await coordinator.RunAsync());

        await outer.DisposeAsync();
    }
}
