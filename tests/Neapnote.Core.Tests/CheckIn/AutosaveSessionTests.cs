using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;

namespace Neapnote.Core.Tests.CheckIn;

public class AutosaveSessionTests
{
    private readonly List<ModulePayload> _saved = [];
    private readonly List<TaskCompletionSource> _timers = [];
    private Exception? _failWith;

    private AutosaveSession CreateSession() => new(
        (payload, _) =>
        {
            if (_failWith is not null)
            {
                throw _failWith;
            }

            _saved.Add(payload);
            return Task.CompletedTask;
        },
        wait: (_, token) =>
        {
            var timer = new TaskCompletionSource();
            token.Register(() => timer.TrySetCanceled(token));
            _timers.Add(timer);
            return timer.Task;
        });

    private static EnergyPayload Energy(int value) => new() { Overall = value };

    [Fact]
    public async Task Rapid_changes_save_only_the_latest_payload()
    {
        await using var session = CreateSession();

        session.Queue(Energy(1));
        session.Queue(Energy(2));
        session.Queue(Energy(3));
        Assert.Empty(_saved);
        Assert.Equal(AutosaveState.Pending, session.State);

        _timers[^1].SetResult();
        await session.FlushAsync();

        Assert.Equal([Energy(3)], _saved);
        Assert.Equal(AutosaveState.Saved, session.State);
    }

    [Fact]
    public async Task Flush_saves_without_waiting_for_the_delay()
    {
        await using var session = CreateSession();
        session.Queue(Energy(4));

        await session.FlushAsync();

        Assert.Equal([Energy(4)], _saved);
    }

    [Fact]
    public async Task A_cancelled_timer_does_not_save_twice()
    {
        await using var session = CreateSession();
        session.Queue(Energy(1));
        await session.FlushAsync();

        await Task.Yield();

        Assert.Single(_saved);
    }

    [Fact]
    public async Task Flush_without_a_change_does_nothing()
    {
        await using var session = CreateSession();

        await session.FlushAsync();

        Assert.Empty(_saved);
        Assert.Equal(AutosaveState.Idle, session.State);
    }

    [Fact]
    public async Task Failure_is_reported_by_type_only_and_can_be_retried()
    {
        await using var session = CreateSession();
        _failWith = new InvalidOperationException("secret health detail");
        session.Queue(Energy(2));

        await session.FlushAsync();

        Assert.Equal(AutosaveState.Failed, session.State);
        Assert.Equal(nameof(InvalidOperationException), session.LastErrorType);

        _failWith = null;
        await session.RetryAsync();

        Assert.Equal([Energy(2)], _saved);
        Assert.Equal(AutosaveState.Saved, session.State);
        Assert.Null(session.LastErrorType);
    }

    [Fact]
    public async Task A_newer_change_replaces_the_failed_payload()
    {
        await using var session = CreateSession();
        _failWith = new IOException();
        session.Queue(Energy(2));
        await session.FlushAsync();

        _failWith = null;
        session.Queue(Energy(5));
        await session.FlushAsync();
        await session.RetryAsync();

        Assert.Equal([Energy(5)], _saved);
    }

    [Fact]
    public async Task Dispose_flushes_a_pending_change()
    {
        var session = CreateSession();
        session.Queue(Energy(3));

        await session.DisposeAsync();

        Assert.Equal([Energy(3)], _saved);
        session.Queue(Energy(4));
        Assert.Single(_saved);
    }

    [Fact]
    public async Task Close_saves_a_waiting_change_and_ignores_later_ones()
    {
        var session = CreateSession();
        session.Queue(Energy(1));

        Assert.Null(await session.CloseAsync());
        _timers[^1].TrySetResult();
        session.Queue(Energy(2));
        await session.FlushAsync();
        await session.DisposeAsync();

        Assert.Equal([Energy(1)], _saved);
        Assert.Equal(AutosaveState.Saved, session.State);
    }

    [Fact]
    public async Task Close_waits_for_a_save_that_is_already_running_and_then_saves_the_newer_change()
    {
        var running = new TaskCompletionSource();
        var saved = new List<ModulePayload>();
        var session = new AutosaveSession(async (payload, _) =>
        {
            await running.Task;
            saved.Add(payload);
        });
        session.Queue(Energy(1));
        var flush = session.FlushAsync();
        session.Queue(Energy(2));

        var close = session.CloseAsync();
        Assert.False(close.IsCompleted);
        running.SetResult();
        await close;
        await flush;

        Assert.Equal([Energy(1), Energy(2)], saved);
    }

    [Fact]
    public async Task Close_reports_a_failed_save_without_throwing()
    {
        var session = CreateSession();
        _failWith = new IOException();
        session.Queue(Energy(1));

        Assert.Equal(nameof(IOException), await session.CloseAsync());
        _failWith = null;
        session.Queue(Energy(2));
        await session.FlushAsync();
        Assert.Empty(_saved);
    }

    [Fact]
    public async Task Pending_saves_flush_or_close_every_tracked_session_but_not_released_ones()
    {
        var pending = new PendingSaves();
        var first = CreateSession();
        var second = CreateSession();
        using var _ = pending.Track(first);
        pending.Track(second).Dispose();
        first.Queue(Energy(1));
        second.Queue(Energy(2));

        await pending.FlushAllAsync();
        Assert.Equal([Energy(1)], _saved);

        first.Queue(Energy(3));
        Assert.Empty(await pending.FlushAndCloseAllAsync());
        first.Queue(Energy(4));
        await first.FlushAsync();
        Assert.Equal([Energy(1), Energy(3)], _saved);
    }

    [Fact]
    public async Task Flush_and_close_returns_the_error_types_of_failed_saves()
    {
        var pending = new PendingSaves();
        var session = CreateSession();
        using var _ = pending.Track(session);
        _failWith = new InvalidOperationException();
        session.Queue(Energy(1));

        Assert.Equal([nameof(InvalidOperationException)], await pending.FlushAndCloseAllAsync());
    }
}
