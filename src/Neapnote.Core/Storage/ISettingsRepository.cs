namespace Neapnote.Core.Storage;

/// <summary>
/// Encrypted key-value settings. Keys starting with <c>sys.</c> are reserved for the storage layer.
/// </summary>
public interface ISettingsRepository
{
    /// <exception cref="RecordUnreadableException">The stored value cannot be decrypted.</exception>
    Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);

    Task SetAsync(string key, string value, CancellationToken cancellationToken = default);

    Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default);
}
