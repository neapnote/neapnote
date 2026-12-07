namespace Neapnote.Core.Storage;

/// <summary>Why the data key could not be used with the database (key check).</summary>
public enum KeyMismatchReason
{
    /// <summary>No data key is stored, but the database already holds encrypted records.</summary>
    KeyMissing,

    /// <summary>The stored data key has the wrong length.</summary>
    KeyInvalid,

    /// <summary>The key check record could not be decrypted with the stored key.</summary>
    CheckFailed,

    /// <summary>The database holds encrypted records but no key check record.</summary>
    CheckMissing,

    /// <summary>The wrapped data key and the platform key store disagree (one of them is missing).</summary>
    KeyStoreInconsistent,
}

/// <summary>
/// The stored data key does not fit the database. No data is read or written while this condition holds.
/// </summary>
public sealed class KeyMismatchException(KeyMismatchReason reason)
    : Exception($"The data key does not match the database ({reason}).")
{
    public KeyMismatchReason Reason { get; } = reason;
}
