namespace Neapnote.Core.Storage;

/// <summary>
/// Keeps the last loads for a few keys until one of its <see cref="ChangeCount"/>s moves on. Callers at the same time
/// share the load; a failed or cancelled load is not kept. When all slots are taken, the key used longest ago makes
/// room. The decrypted data stays in memory only.
/// </summary>
internal sealed class SharedLoad<TKey, T>
    where TKey : IEquatable<TKey>
{
    private readonly Lock _gate = new();
    private readonly ChangeCount[] _changes;
    private readonly int _capacity;

    // Most recently used first.
    private readonly List<(TKey Key, long Version, Task<T> Load)> _slots;

    /// <summary>One slot: only the last key is kept.</summary>
    /// <param name="changes">
    /// The counts the load depends on. Each one only rises, so their sum changes exactly when one of them does.
    /// </param>
    public SharedLoad(params ChangeCount[] changes)
        : this(1, changes)
    {
    }

    /// <param name="capacity">How many keys are kept at the same time.</param>
    /// <param name="changes">
    /// The counts the load depends on. Each one only rises, so their sum changes exactly when one of them does.
    /// </param>
    public SharedLoad(int capacity, params ChangeCount[] changes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _capacity = capacity;
        _changes = changes;
        _slots = new(capacity);
    }

    public Task<T> GetAsync(TKey key, Func<CancellationToken, Task<T>> load,
        CancellationToken cancellationToken = default)
    {
        Task<T> task;
        lock (_gate)
        {
            // Taken before the load starts: a write during the load leaves the result marked as older.
            var version = Version();
            var index = _slots.FindIndex(s => s.Key.Equals(key));
            if (index >= 0 && _slots[index] is var slot && slot.Version == version && !IsBroken(slot.Load))
            {
                task = slot.Load;
                _slots.RemoveAt(index);
                _slots.Insert(0, slot);
            }
            else
            {
                if (index >= 0)
                {
                    _slots.RemoveAt(index);
                }
                else if (_slots.Count == _capacity)
                {
                    _slots.RemoveAt(_slots.Count - 1);
                }

                // The shared load runs without the token of the first caller; each caller stops waiting on its own.
                task = load(CancellationToken.None);
                _slots.Insert(0, (key, version, task));
            }
        }

        return task.WaitAsync(cancellationToken);
    }

    private long Version()
    {
        var sum = 0L;
        foreach (var count in _changes)
        {
            sum += count.Version;
        }

        return sum;
    }

    private static bool IsBroken(Task task) => task.IsFaulted || task.IsCanceled;
}
