namespace Neapnote.Core.Storage;

/// <summary>
/// Counts writes to one kind of stored data. Loaded windows stay valid until the count moves on (<c>SharedLoad</c>),
/// so pages that open again read nothing. Kept only in memory.
/// </summary>
public abstract class ChangeCount
{
    private long _version;

    public long Version => Interlocked.Read(ref _version);

    /// <summary>Called by every write path after it changed the data, also after a failed write that may have.</summary>
    public void Notify() => Interlocked.Increment(ref _version);
}

/// <summary>Writes to the stored entries (save, delete, restore, merge).</summary>
public sealed class EntryChanges : ChangeCount;

/// <summary>
/// Writes that change the day values from Health Connect: stored samples (sync, delete) and the source choice.
/// </summary>
public sealed class HealthValueChanges : ChangeCount;
