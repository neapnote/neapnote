using Neapnote.Core.Platform;

namespace Neapnote.Data.Keys;

/// <summary>
/// A key store that can start over after an explicit recovery: the old key material is moved
/// aside by the caller, never deleted, and the next created data key must not touch the old wrapping key.
/// </summary>
public interface IRenewableKeyStore : ISecureKeyStore
{
    /// <summary>Files that hold the stored data key and move aside together with the database.</summary>
    IReadOnlyList<string> KeyFiles { get; }

    /// <summary>
    /// Prepares the next data key to be created under new key material. Existing key material stays untouched.
    /// </summary>
    /// <exception cref="Neapnote.Core.Storage.KeyStoreUnavailableException">The platform key store does not answer.</exception>
    Task PrepareNewKeyAsync(CancellationToken cancellationToken = default);
}
