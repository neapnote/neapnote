namespace Neapnote.Data.Keys;

/// <summary>
/// Formats of the wrapped data key. Version 1 (61 bytes): version, nonce (12), ciphertext (32),
/// tag (16); the version byte is the associated data, the wrapping key is generation 1. Version 2 (63 bytes):
/// version, wrapping-key generation (uint16, big endian), nonce, ciphertext, tag; version and generation are the
/// associated data, so the generation cannot be changed unnoticed. Generation 1 is always written as version 1.
/// </summary>
public static class DataKeyFile
{
    public const byte CurrentVersion = 1;
    public const int NonceSize = 12;
    public const int KeySize = 32;
    public const int TagSize = 16;
    public const int Length = 1 + NonceSize + KeySize + TagSize;
    public const byte GenerationVersion = 2;
    public const int GenerationLength = Length + 2;
    public const int MaxGeneration = ushort.MaxValue;

    /// <summary>A decoded key file: the wrapped key and the generation of the wrapping key that protects it.</summary>
    public sealed record Content(WrappedKey Key, int Generation);

    public static byte[] AssociatedData(byte version) => [version];

    public static byte[] AssociatedDataFor(int generation) =>
        generation == 1 ? AssociatedData(CurrentVersion) : [GenerationVersion, (byte)(generation >> 8), (byte)generation];

    public static byte[] Encode(WrappedKey wrapped)
    {
        if (wrapped.Nonce.Length != NonceSize || wrapped.Ciphertext.Length != KeySize || wrapped.Tag.Length != TagSize)
        {
            throw new ArgumentException("The wrapped key has an unexpected shape.", nameof(wrapped));
        }

        var bytes = new byte[Length];
        bytes[0] = CurrentVersion;
        wrapped.Nonce.CopyTo(bytes, 1);
        wrapped.Ciphertext.CopyTo(bytes, 1 + NonceSize);
        wrapped.Tag.CopyTo(bytes, 1 + NonceSize + KeySize);
        return bytes;
    }

    public static byte[] Encode(WrappedKey wrapped, int generation)
    {
        if (generation is < 1 or > MaxGeneration)
        {
            throw new ArgumentOutOfRangeException(nameof(generation));
        }

        if (generation == 1)
        {
            return Encode(wrapped);
        }

        var v1 = Encode(wrapped);
        var bytes = new byte[GenerationLength];
        bytes[0] = GenerationVersion;
        bytes[1] = (byte)(generation >> 8);
        bytes[2] = (byte)generation;
        v1.AsSpan(1).CopyTo(bytes.AsSpan(3));
        return bytes;
    }

    /// <returns><c>null</c> if the length or the version is not a known one.</returns>
    public static Content? Read(ReadOnlySpan<byte> bytes)
    {
        if (Decode(bytes) is { } v1)
        {
            return new Content(v1, 1);
        }

        if (bytes.Length != GenerationLength || bytes[0] != GenerationVersion)
        {
            return null;
        }

        var generation = (bytes[1] << 8) | bytes[2];
        if (generation < 2)
        {
            return null;
        }

        var key = new WrappedKey(
            bytes.Slice(3, NonceSize).ToArray(),
            bytes.Slice(3 + NonceSize, KeySize).ToArray(),
            bytes.Slice(3 + NonceSize + KeySize, TagSize).ToArray());
        return new Content(key, generation);
    }

    /// <returns><c>null</c> if the length or the version is not the known one (version 1 only).</returns>
    public static WrappedKey? Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Length || bytes[0] != CurrentVersion)
        {
            return null;
        }

        return new WrappedKey(
            bytes.Slice(1, NonceSize).ToArray(),
            bytes.Slice(1 + NonceSize, KeySize).ToArray(),
            bytes.Slice(1 + NonceSize + KeySize, TagSize).ToArray());
    }
}
