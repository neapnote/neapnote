using System.Diagnostics;
using System.Security.Cryptography;

namespace Neapnote.Data.Crypto;

/// <summary>
/// AES-256-GCM for single records: random 12-byte nonce per write, 16-byte tag, associated data
/// binds the ciphertext to its row. Holds a private copy of the key and wipes it on dispose.
/// </summary>
/// <remarks>
/// Creating an <see cref="AesGcm"/> is expensive on Android (about 0.2 ms per record), so instances are rented from a
/// small pool and returned after each call. An instance is used by one thread at a time. Dispose frees every pooled
/// instance; an instance still rented at that moment is freed when it comes back.
/// Drawing random bytes is expensive on Android per call as well, so nonces come from a block of random bytes filled at
/// once: each 12-byte slice is handed out once and wiped in the block; the nonce stays random per write.
/// </remarks>
internal sealed class RecordCipher : IDisposable
{
    public const int KeySize = 32;
    public const int NonceSize = 12;
    public const int TagSize = 16;

    private const int NoncesPerBlock = 340;

    private static readonly int MaxPooled = Math.Clamp(Environment.ProcessorCount, 2, 8);

    private readonly byte[] _key;
    private readonly Lock _poolLock = new();
    private readonly Stack<AesGcm> _pool = new();
    private readonly byte[] _nonceBlock = new byte[NoncesPerBlock * NonceSize];
    private int _nonceOffset = NoncesPerBlock * NonceSize;
    private bool _disposed;
    private long _nonceTicks;
    private long _rentTicks;
    private long _encryptTicks;

    public RecordCipher(ReadOnlySpan<byte> key)
    {
        if (key.Length != KeySize)
        {
            throw new ArgumentException($"The key must be {KeySize} bytes long.", nameof(key));
        }

        _key = key.ToArray();
    }

    /// <summary>
    /// Time spent in <see cref="Encrypt"/> so far, split into drawing the nonce, allocating the buffers plus renting a
    /// cipher instance, and encrypting (Stopwatch ticks).
    /// Writes run one after another (<c>RunWriteAsync</c>), so the difference around a write is that write's share.
    /// </summary>
    public EncryptTimes EncryptTime =>
        new(Interlocked.Read(ref _nonceTicks), Interlocked.Read(ref _rentTicks), Interlocked.Read(ref _encryptTicks));

    /// <summary>Number of idle instances in the pool (for tests).</summary>
    internal int PooledCount
    {
        get
        {
            lock (_poolLock)
            {
                return _pool.Count;
            }
        }
    }

    /// <exception cref="ObjectDisposedException">The cipher has been disposed.</exception>
    public EncryptedRecord Encrypt(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> associatedData)
    {
        var start = Stopwatch.GetTimestamp();
        var nonce = DrawNonce();
        var nonceDrawn = Stopwatch.GetTimestamp();
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        var aes = Rent();
        try
        {
            var rented = Stopwatch.GetTimestamp();
            aes.Encrypt(nonce, plaintext, ciphertext, tag, associatedData);
            Interlocked.Add(ref _nonceTicks, nonceDrawn - start);
            Interlocked.Add(ref _rentTicks, rented - nonceDrawn);
            Interlocked.Add(ref _encryptTicks, Stopwatch.GetTimestamp() - rented);
        }
        finally
        {
            Return(aes);
        }

        return new EncryptedRecord(nonce, ciphertext, tag);
    }

    /// <exception cref="CryptographicException">The record was modified or belongs to other associated data.</exception>
    /// <exception cref="ObjectDisposedException">The cipher has been disposed.</exception>
    public byte[] Decrypt(EncryptedRecord record, ReadOnlySpan<byte> associatedData)
    {
        if (record.Nonce.Length != NonceSize || record.Tag.Length != TagSize)
        {
            throw new CryptographicException("The record has an invalid nonce or tag length.");
        }

        var plaintext = new byte[record.Ciphertext.Length];
        var aes = Rent();
        try
        {
            aes.Decrypt(record.Nonce, record.Ciphertext, record.Tag, plaintext, associatedData);
        }
        finally
        {
            Return(aes);
        }

        return plaintext;
    }

    public void Dispose()
    {
        lock (_poolLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            while (_pool.TryPop(out var aes))
            {
                aes.Dispose();
            }

            CryptographicOperations.ZeroMemory(_key);
            CryptographicOperations.ZeroMemory(_nonceBlock);
        }
    }

    private byte[] DrawNonce()
    {
        var nonce = new byte[NonceSize];
        lock (_poolLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_nonceOffset == _nonceBlock.Length)
            {
                RandomNumberGenerator.Fill(_nonceBlock);
                _nonceOffset = 0;
            }

            var slice = _nonceBlock.AsSpan(_nonceOffset, NonceSize);
            slice.CopyTo(nonce);
            slice.Clear();
            _nonceOffset += NonceSize;
        }

        return nonce;
    }

    private AesGcm Rent()
    {
        lock (_poolLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_pool.TryPop(out var pooled))
            {
                return pooled;
            }

            // Created under the lock so that Dispose cannot wipe the key halfway through.
            return new AesGcm(_key, TagSize);
        }
    }

    private void Return(AesGcm aes)
    {
        lock (_poolLock)
        {
            if (!_disposed && _pool.Count < MaxPooled)
            {
                _pool.Push(aes);
                return;
            }
        }

        aes.Dispose();
    }
}

/// <summary>Accumulated <see cref="RecordCipher.Encrypt"/> time in Stopwatch ticks.</summary>
internal readonly record struct EncryptTimes(long NonceTicks, long RentTicks, long EncryptTicks)
{
    public static EncryptTimes operator -(EncryptTimes later, EncryptTimes earlier) =>
        new(later.NonceTicks - earlier.NonceTicks, later.RentTicks - earlier.RentTicks,
            later.EncryptTicks - earlier.EncryptTicks);

    public long NonceMs => Ms(NonceTicks);

    public long RentMs => Ms(RentTicks);

    public long EncryptMs => Ms(EncryptTicks);

    private static long Ms(long ticks) => (long)Stopwatch.GetElapsedTime(0, ticks).TotalMilliseconds;
}
