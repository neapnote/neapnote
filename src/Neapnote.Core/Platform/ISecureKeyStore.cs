namespace Neapnote.Core.Platform;

/// <summary>
/// Hardware-backed storage for small secrets such as the data key (Android: SecureStorage / Keystore).
/// </summary>
public interface ISecureKeyStore
{
    /// <summary>Returns the stored value, or <c>null</c> if no value exists under <paramref name="name"/>.</summary>
    Task<byte[]?> GetAsync(string name, CancellationToken cancellationToken = default);

    Task SetAsync(string name, byte[] value, CancellationToken cancellationToken = default);

    Task RemoveAsync(string name, CancellationToken cancellationToken = default);
}
