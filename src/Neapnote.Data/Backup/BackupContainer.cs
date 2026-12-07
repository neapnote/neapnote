using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Neapnote.Core.Backup;

namespace Neapnote.Data.Backup;

/// <summary>
/// The <c>.neapbak</c> container: magic <c>NPBK</c>, container version, KDF id, iterations (int32,
/// big endian), salt (16), nonce (12), ciphertext, tag (16). The whole header is associated data. The plaintext is
/// gzip-compressed JSON. Synchronous and CPU-bound (PBKDF2); callers run it off the UI thread.
/// </summary>
internal static class BackupContainer
{
    private static readonly byte[] Magic = "NPBK"u8.ToArray();

    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int HeaderSize = 4 + 1 + 1 + 4 + SaltSize + NonceSize;

    /// <exception cref="BackupException">
    /// <see cref="BackupFailure.TooLarge"/> if the content or the finished file would exceed the limits that
    /// <see cref="Decrypt"/> enforces: a backup that cannot be restored must not be written.
    /// </exception>
    public static byte[] Encrypt(byte[] json, string passphrase, int iterations,
        int maxPlainBytes = BackupFormat.MaxDecompressedBytes, int maxFileBytes = BackupFormat.MaxFileBytes) =>
        Encrypt(plain => plain.Write(json), passphrase, iterations, maxPlainBytes, maxFileBytes);

    /// <summary>
    /// Like <see cref="Encrypt(byte[], string, int, int, int)"/>, but <paramref name="writePlain"/> writes the JSON
    /// straight into the compressor: the plain document never exists as one buffer.
    /// </summary>
    public static byte[] Encrypt(Action<Stream> writePlain, string passphrase, int iterations,
        int maxPlainBytes = BackupFormat.MaxDecompressedBytes, int maxFileBytes = BackupFormat.MaxFileBytes)
    {
        if (iterations is < BackupFormat.MinIterations or > BackupFormat.MaxIterations)
        {
            throw new ArgumentOutOfRangeException(nameof(iterations));
        }

        var compressed = Compress(writePlain, maxPlainBytes);
        if ((long)HeaderSize + compressed.Length + TagSize > maxFileBytes)
        {
            CryptographicOperations.ZeroMemory(compressed);
            throw new BackupException(BackupFailure.TooLarge);
        }

        var result = new byte[HeaderSize + compressed.Length + TagSize];
        var header = result.AsSpan(0, HeaderSize);
        Magic.CopyTo(header);
        header[4] = BackupFormat.ContainerVersion;
        header[5] = BackupFormat.KdfPbkdf2Sha256;
        BinaryPrimitives.WriteInt32BigEndian(header[6..], iterations);
        RandomNumberGenerator.Fill(header.Slice(10, SaltSize));
        RandomNumberGenerator.Fill(header.Slice(10 + SaltSize, NonceSize));

        var key = DeriveKey(passphrase, header.Slice(10, SaltSize), iterations);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(header.Slice(10 + SaltSize, NonceSize), compressed,
                result.AsSpan(HeaderSize, compressed.Length), result.AsSpan(HeaderSize + compressed.Length, TagSize), header);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(compressed);
        }

        return result;
    }

    /// <summary>Reads the iteration count after checking the header, without deriving a key.</summary>
    public static int ReadIterations(ReadOnlySpan<byte> file) => ParseHeader(file);

    public static byte[] Decrypt(ReadOnlySpan<byte> file, string passphrase) =>
        Decrypt(file, passphrase, plain =>
        {
            using var output = new MemoryStream();
            plain.CopyTo(output);
            return output.ToArray();
        });

    /// <summary>
    /// Decrypts and hands the decompressed JSON to <paramref name="readPlain"/> as a stream, bounded to
    /// <paramref name="maxPlainBytes"/>: the authentic content is trusted only up to the limit, so a "zip bomb"
    /// signed with a known passphrase cannot exhaust memory.
    /// </summary>
    public static T Decrypt<T>(ReadOnlySpan<byte> file, string passphrase, Func<Stream, T> readPlain,
        int maxPlainBytes = BackupFormat.MaxDecompressedBytes)
    {
        var iterations = ParseHeader(file);
        var header = file[..HeaderSize];
        var ciphertext = file[HeaderSize..^TagSize];
        var tag = file[^TagSize..];

        var key = DeriveKey(passphrase, header.Slice(10, SaltSize), iterations);
        var compressed = new byte[ciphertext.Length];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(header.Slice(10 + SaltSize, NonceSize), ciphertext, tag, compressed, header);
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(compressed);
            throw new BackupException(BackupFailure.WrongPassphraseOrDamaged);
        }

        try
        {
            using var input = new MemoryStream(compressed, writable: false);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var bounded = new BoundedStream(gzip, maxPlainBytes);
            return readPlain(bounded);
        }
        catch (InvalidDataException)
        {
            throw new BackupException(BackupFailure.InvalidContent);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(compressed);
        }
    }

    private static int ParseHeader(ReadOnlySpan<byte> file)
    {
        if (file.Length > BackupFormat.MaxFileBytes)
        {
            throw new BackupException(BackupFailure.TooLarge);
        }

        if (file.Length < HeaderSize + TagSize || !file[..4].SequenceEqual(Magic))
        {
            throw new BackupException(BackupFailure.NotABackup);
        }

        if (file[4] != BackupFormat.ContainerVersion || file[5] != BackupFormat.KdfPbkdf2Sha256)
        {
            throw new BackupException(file[4] > BackupFormat.ContainerVersion || file[5] > BackupFormat.KdfPbkdf2Sha256
                ? BackupFailure.UnsupportedVersion
                : BackupFailure.NotABackup);
        }

        var iterations = BinaryPrimitives.ReadInt32BigEndian(file[6..]);
        if (iterations is < BackupFormat.MinIterations or > BackupFormat.MaxIterations)
        {
            throw new BackupException(BackupFailure.InvalidParameters);
        }

        return iterations;
    }

    private static byte[] DeriveKey(string passphrase, ReadOnlySpan<byte> salt, int iterations)
    {
        // NFC so the same typed passphrase gives the same key on every device and keyboard.
        var bytes = Encoding.UTF8.GetBytes(passphrase.Normalize(NormalizationForm.FormC));
        try
        {
            return Rfc2898DeriveBytes.Pbkdf2(bytes, salt, iterations, HashAlgorithmName.SHA256, 32);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static byte[] Compress(Action<Stream> writePlain, int maxPlainBytes)
    {
        using var output = new MemoryStream();
        try
        {
            using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
            using (var bounded = new BoundedStream(gzip, maxPlainBytes))
            {
                writePlain(bounded);
            }

            return output.ToArray();
        }
        finally
        {
            // The compressed plaintext; the copy returned is zeroed by the caller.
            CryptographicOperations.ZeroMemory(output.GetBuffer());
        }
    }
}
