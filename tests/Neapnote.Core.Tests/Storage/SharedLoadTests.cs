using Neapnote.Core.Storage;

namespace Neapnote.Core.Tests.Storage;

public class SharedLoadTests
{
    private readonly EntryChanges _changes = new();
    private int _loads;

    private SharedLoad<int, int> Create() => new(_changes);

    private Task<int> Load(CancellationToken _)
    {
        _loads++;
        return Task.FromResult(_loads);
    }

    [Fact]
    public async Task The_same_key_without_a_change_loads_once()
    {
        var shared = Create();

        var first = await shared.GetAsync(1, Load);
        var second = await shared.GetAsync(1, Load);

        Assert.Equal(1, _loads);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Callers_at_the_same_time_share_one_load()
    {
        var shared = Create();
        var gate = new TaskCompletionSource<int>();
        var calls = 0;

        var a = shared.GetAsync(1, _ => { calls++; return gate.Task; });
        var b = shared.GetAsync(1, _ => { calls++; return gate.Task; });
        gate.SetResult(7);

        int[] results = await Task.WhenAll(a, b);
        Assert.Equal([7, 7], results);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task A_change_of_the_entries_loads_again()
    {
        var shared = Create();
        await shared.GetAsync(1, Load);

        _changes.Notify();
        var after = await shared.GetAsync(1, Load);

        Assert.Equal(2, after);
    }

    [Fact]
    public async Task Another_key_loads_again()
    {
        var shared = Create();
        await shared.GetAsync(1, Load);

        await shared.GetAsync(2, Load);

        Assert.Equal(2, _loads);
    }

    [Fact]
    public async Task A_change_during_the_load_is_not_hidden_by_it()
    {
        var shared = Create();
        await shared.GetAsync(1, _ =>
        {
            _changes.Notify();
            return Task.FromResult(0);
        });

        var next = await shared.GetAsync(1, Load);

        Assert.Equal(1, next);
    }

    [Fact]
    public async Task A_failed_load_is_not_kept()
    {
        var shared = Create();
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => shared.GetAsync(1, _ => Task.FromException<int>(new InvalidOperationException())));

        var next = await shared.GetAsync(1, Load);

        Assert.Equal(1, next);
    }

    [Fact]
    public async Task A_cancelled_caller_does_not_cancel_the_load_of_the_others()
    {
        var shared = Create();
        var gate = new TaskCompletionSource<int>();
        using var cancel = new CancellationTokenSource();

        var cancelled = shared.GetAsync(1, _ => gate.Task, cancel.Token);
        var other = shared.GetAsync(1, _ => gate.Task);
        await cancel.CancelAsync();
        gate.SetResult(3);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        Assert.Equal(3, await other);
    }

    [Fact]
    public async Task A_change_of_any_of_two_counts_loads_again()
    {
        var health = new HealthValueChanges();
        var shared = new SharedLoad<int, int>(_changes, health);
        await shared.GetAsync(1, Load);
        Assert.Equal(1, await shared.GetAsync(1, Load));

        health.Notify();
        Assert.Equal(2, await shared.GetAsync(1, Load));
        Assert.Equal(2, await shared.GetAsync(1, Load));

        _changes.Notify();
        Assert.Equal(3, await shared.GetAsync(1, Load));
    }
    [Fact]
    public async Task Two_slots_keep_two_keys_used_in_turn()
    {
        var shared = new SharedLoad<int, int>(2, _changes);

        for (var i = 0; i < 3; i++)
        {
            await shared.GetAsync(1, Load);
            await shared.GetAsync(2, Load);
        }

        Assert.Equal(2, _loads);
    }

    [Fact]
    public async Task Two_slots_drop_the_key_used_longest_ago()
    {
        var shared = new SharedLoad<int, int>(2, _changes);
        await shared.GetAsync(1, Load);
        await shared.GetAsync(2, Load);
        await shared.GetAsync(1, Load);

        await shared.GetAsync(3, Load);
        await shared.GetAsync(1, Load);
        Assert.Equal(3, _loads);

        await shared.GetAsync(2, Load);
        Assert.Equal(4, _loads);
    }

    [Fact]
    public async Task A_change_loads_every_slot_again()
    {
        var shared = new SharedLoad<int, int>(2, _changes);
        await shared.GetAsync(1, Load);
        await shared.GetAsync(2, Load);

        _changes.Notify();
        await shared.GetAsync(1, Load);
        await shared.GetAsync(2, Load);

        Assert.Equal(4, _loads);
    }

    [Fact]
    public void Fewer_than_one_slot_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SharedLoad<int, int>(0, _changes));
    }
}
