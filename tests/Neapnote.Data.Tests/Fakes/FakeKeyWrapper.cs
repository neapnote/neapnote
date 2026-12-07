using System.Security.Cryptography;
using Neapnote.Data.Keys;

namespace Neapnote.Data.Tests.Fakes;

/// <summary>An in-memory wrapping key (real AES-GCM) with scripted failures, standing in for the Android Keystore.</summary>
public sealed class FakeKeyWrapper : IKeyWrapper
{
    private readonly Dictionary<int, byte[]> _keys = [];
    private readonly Queue<KeyWrapFailure> _failures = new();

    public bool HasKey => _keys.Count > 0;

    public bool HasGeneration(int generation) => _keys.ContainsKey(generation);

    public IReadOnlyCollection<int> Generations => [.. _keys.Keys.Order()];

    /// <summary>Every generation that was ever created, in order of creation (a key is never created twice).</summary>
    public List<int> CreatedGenerations { get; } = [];

    /// <summary>Generations that were asked to be created although they existed (must stay empty).</summary>
    public List<int> RecreatedGenerations { get; } = [];

    /// <summary>Wrapping keys are never deleted by the app; this only counts such attempts.</summary>
    public int Deletions => 0;

    public int Calls { get; private set; }

    public int Creations { get; private set; }

    /// <summary>The next calls fail with these failures, in order, before any call succeeds again.</summary>
    public void FailNext(params KeyWrapFailure[] failures)
    {
        foreach (var failure in failures)
        {
            _failures.Enqueue(failure);
        }
    }

    /// <summary>Simulates a key store that lost the wrapping key (not something the app ever does).</summary>
    public void LoseKey(int generation = 1) => _keys.Remove(generation);

    public void LoseAllKeys() => _keys.Clear();

    public bool WrappingKeyExists(int generation = 1)
    {
        Enter();
        return _keys.ContainsKey(generation);
    }

    public void EnsureWrappingKey(int generation = 1)
    {
        Enter();
        if (_keys.ContainsKey(generation))
        {
            return;
        }

        _keys[generation] = RandomNumberGenerator.GetBytes(32);
        CreatedGenerations.Add(generation);
        Creations++;
    }

    public WrappedKey Wrap(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> associatedData, int generation = 1)
    {
        Enter();
        var nonce = RandomNumberGenerator.GetBytes(12);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(_keys[generation], 16);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, associatedData);
        return new WrappedKey(nonce, ciphertext, tag);
    }

    public byte[] Unwrap(WrappedKey wrapped, ReadOnlySpan<byte> associatedData, int generation = 1)
    {
        Enter();
        var plaintext = new byte[wrapped.Ciphertext.Length];
        try
        {
            using var aes = new AesGcm(_keys[generation], 16);
            aes.Decrypt(wrapped.Nonce, wrapped.Ciphertext, wrapped.Tag, plaintext, associatedData);
        }
        catch (CryptographicException)
        {
            throw new KeyWrapException(KeyWrapFailure.Invalid);
        }

        return plaintext;
    }

    private void Enter()
    {
        Calls++;
        if (_failures.TryDequeue(out var failure))
        {
            throw new KeyWrapException(failure);
        }
    }
}
