namespace Neapnote.Core.Backup;

/// <summary>
/// The safety copy made before a restore: the whole database as it was, encrypted with the device
/// key, at most one, for seven days. Copies set aside after a key mismatch are not part of it.
/// </summary>
public interface IRestoreCopies
{
    /// <summary>Whether a safety copy is stored (the delete confirmation names it then).</summary>
    Task<bool> ExistsAsync(CancellationToken cancellationToken = default);

    /// <summary>Removes every safety copy, for "Delete read values". Returns how many were removed.</summary>
    Task<int> DeleteAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Removes safety copies older than seven days; runs at the app start. Returns how many were removed.</summary>
    Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default);
}

/// <summary>Without a database there are no copies (default until the host registers the real store).</summary>
public sealed class NoRestoreCopies : IRestoreCopies
{
    public Task<bool> ExistsAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);

    public Task<int> DeleteAllAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);

    public Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
}
