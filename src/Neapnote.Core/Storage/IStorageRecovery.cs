namespace Neapnote.Core.Storage;

/// <summary>
/// The explicit ways out of a storage state the app cannot repair on its own. Nothing here runs
/// by itself and nothing is deleted: unreadable data is moved aside, and only the newest three sets are kept.
/// </summary>
public interface IStorageRecovery
{
    /// <summary>
    /// Starts over with a new database and a new data key after <see cref="KeyMismatchException"/>. The unreadable
    /// database and the old key file are moved aside; the old platform key is not touched.
    /// </summary>
    /// <exception cref="InvalidOperationException">The database is not in the key-mismatch state.</exception>
    /// <exception cref="KeyStoreUnavailableException">The platform key store does not answer; nothing was changed.</exception>
    Task StartFreshAfterKeyMismatchAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves every stored setting that cannot be decrypted aside (encrypted as it was) so that its defaults apply.
    /// The database must be open, so the key check has passed.
    /// </summary>
    /// <returns>The number of settings moved aside.</returns>
    Task<int> SetAsideUnreadableSettingsAsync(CancellationToken cancellationToken = default);
}
