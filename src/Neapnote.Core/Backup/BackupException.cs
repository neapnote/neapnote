namespace Neapnote.Core.Backup;

public enum BackupFailure
{
    /// <summary>The file does not start with the backup magic or is too short.</summary>
    NotABackup,

    /// <summary>The file was written by a newer app version (format or key derivation).</summary>
    UnsupportedVersion,

    /// <summary>The header asks for more or fewer KDF iterations than the app accepts.</summary>
    InvalidParameters,

    /// <summary>The file or its decompressed content exceeds the size limits.</summary>
    TooLarge,

    /// <summary>Wrong passphrase or a modified file: AES-GCM cannot tell them apart.</summary>
    WrongPassphraseOrDamaged,

    /// <summary>The decrypted content is not a valid backup document.</summary>
    InvalidContent,

    /// <summary>Not enough free storage for the safety copy that comes before replacing; nothing was changed.</summary>
    NotEnoughSpace,

    /// <summary>The safety copy before replacing could not be written; nothing was changed.</summary>
    SafetyCopyFailed,
}

/// <summary>
/// A backup could not be written or read. The message is only the failure kind: it never names content,
/// field values, file names or the passphrase.
/// </summary>
public sealed class BackupException(BackupFailure failure) : Exception($"Backup failure: {failure}.")
{
    public BackupFailure Failure { get; } = failure;

    /// <summary>With <see cref="BackupFailure.NotEnoughSpace"/>: about how many bytes are missing, when known.</summary>
    public long? MissingBytes { get; init; }
}
