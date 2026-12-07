namespace Neapnote.Data.Keys;

/// <summary>An AES-GCM result: the platform key store chooses the nonce itself.</summary>
public sealed record WrappedKey(byte[] Nonce, byte[] Ciphertext, byte[] Tag);

public enum KeyWrapFailure
{
    /// <summary>A failure that may be temporary (key store busy, service not ready).</summary>
    Unavailable,

    /// <summary>The wrapping key is unusable for good, or the data does not authenticate.</summary>
    Invalid,
}

/// <summary>Thrown by an <see cref="IKeyWrapper"/>; only the failure kind is carried, never details.</summary>
public sealed class KeyWrapException(KeyWrapFailure failure)
    : Exception($"The key wrapper failed ({failure}).")
{
    public KeyWrapFailure Failure { get; } = failure;
}

/// <summary>
/// The only platform-specific part of the data key storage (Android: a non-exportable AES-256-GCM key in the
/// Android Keystore). Implementations never delete or replace a wrapping key. Each
/// <c>generation</c> is its own key (generation 1 is the original one); a new data key after an explicit recovery
/// gets the next generation so the old wrapping key stays untouched.
/// </summary>
public interface IKeyWrapper
{
    bool WrappingKeyExists(int generation = 1);

    /// <summary>Creates the wrapping key if it does not exist yet; keeps an existing one.</summary>
    void EnsureWrappingKey(int generation = 1);

    WrappedKey Wrap(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> associatedData, int generation = 1);

    byte[] Unwrap(WrappedKey wrapped, ReadOnlySpan<byte> associatedData, int generation = 1);
}
