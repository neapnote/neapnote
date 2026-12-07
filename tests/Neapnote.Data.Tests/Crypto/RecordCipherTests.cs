using System.Security.Cryptography;
using Neapnote.Data.Crypto;

namespace Neapnote.Data.Tests.Crypto;

public class RecordCipherTests
{
    private static readonly byte[] Plaintext = "{\"overall\":3}"u8.ToArray();
    private static readonly byte[] Ad = "neapnote/v1/entry|a"u8.ToArray();

    private readonly RecordCipher _cipher = new(RandomNumberGenerator.GetBytes(RecordCipher.KeySize));

    [Fact]
    public void Roundtrip_returns_the_plaintext()
    {
        var record = _cipher.Encrypt(Plaintext, Ad);

        Assert.Equal(Plaintext, _cipher.Decrypt(record, Ad));
        Assert.Equal(RecordCipher.NonceSize, record.Nonce.Length);
        Assert.Equal(RecordCipher.TagSize, record.Tag.Length);
        Assert.NotEqual(Plaintext, record.Ciphertext);
    }

    [Fact]
    public void Encrypting_adds_up_its_time_and_decrypting_does_not()
    {
        var before = _cipher.EncryptTime;
        var record = _cipher.Encrypt(Plaintext, Ad);
        var afterEncrypt = _cipher.EncryptTime;
        _cipher.Decrypt(record, Ad);

        var spent = afterEncrypt - before;
        Assert.True(spent.NonceTicks > 0);
        Assert.True(spent.RentTicks > 0);
        Assert.True(spent.EncryptTicks > 0);
        Assert.Equal(afterEncrypt, _cipher.EncryptTime);
    }

    [Fact]
    public void Every_write_uses_a_fresh_nonce()
    {
        var first = _cipher.Encrypt(Plaintext, Ad);
        var second = _cipher.Encrypt(Plaintext, Ad);

        Assert.NotEqual(first.Nonce, second.Nonce);
        Assert.NotEqual(first.Ciphertext, second.Ciphertext);
    }

    [Theory]
    [InlineData("nonce")]
    [InlineData("ciphertext")]
    [InlineData("tag")]
    public void A_changed_byte_fails(string part)
    {
        var record = _cipher.Encrypt(Plaintext, Ad);
        var target = part switch
        {
            "nonce" => record.Nonce,
            "ciphertext" => record.Ciphertext,
            _ => record.Tag,
        };
        target[0] ^= 0x01;

        Assert.ThrowsAny<CryptographicException>(() => _cipher.Decrypt(record, Ad));
    }

    [Fact]
    public void Swapped_associated_data_fails()
    {
        var record = _cipher.Encrypt(Plaintext, Ad);

        Assert.ThrowsAny<CryptographicException>(() => _cipher.Decrypt(record, "neapnote/v1/entry|b"u8));
    }

    [Fact]
    public void Another_key_fails()
    {
        var record = _cipher.Encrypt(Plaintext, Ad);
        using var other = new RecordCipher(RandomNumberGenerator.GetBytes(RecordCipher.KeySize));

        Assert.ThrowsAny<CryptographicException>(() => other.Decrypt(record, Ad));
    }

    [Fact]
    public void Invalid_nonce_or_tag_length_fails()
    {
        var record = _cipher.Encrypt(Plaintext, Ad);

        Assert.ThrowsAny<CryptographicException>(() => _cipher.Decrypt(record with { Nonce = new byte[8] }, Ad));
        Assert.ThrowsAny<CryptographicException>(() => _cipher.Decrypt(record with { Tag = new byte[12] }, Ad));
    }

    [Fact]
    public void Keys_other_than_256_bits_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => new RecordCipher(new byte[16]));
    }

    [Fact]
    public void Many_records_roundtrip_and_the_pool_stays_small()
    {
        var records = new EncryptedRecord[20_000];
        for (var i = 0; i < records.Length; i++)
        {
            records[i] = _cipher.Encrypt(BitConverter.GetBytes(i), Ad);
        }

        for (var i = 0; i < records.Length; i++)
        {
            Assert.Equal(i, BitConverter.ToInt32(_cipher.Decrypt(records[i], Ad)));
        }

        Assert.Equal(1, _cipher.PooledCount);
        Assert.Equal(20_000, records.Select(r => Convert.ToHexString(r.Nonce)).Distinct().Count());
    }

    [Fact]
    public void Parallel_encrypting_and_decrypting_gives_the_right_plaintexts()
    {
        var records = new EncryptedRecord[4_000];
        Parallel.For(0, records.Length, i => records[i] = _cipher.Encrypt(BitConverter.GetBytes(i), AdFor(i)));

        Parallel.For(0, records.Length, i =>
        {
            Assert.Equal(i, BitConverter.ToInt32(_cipher.Decrypt(records[i], AdFor(i))));
            Assert.ThrowsAny<CryptographicException>(() => _cipher.Decrypt(records[i], AdFor(i + 1)));
            _cipher.Encrypt(Plaintext, Ad);
        });

        Assert.InRange(_cipher.PooledCount, 1, Math.Clamp(Environment.ProcessorCount, 2, 8));
    }

    [Fact]
    public void A_failed_decrypt_returns_the_instance_to_the_pool()
    {
        var record = _cipher.Encrypt(Plaintext, Ad);

        for (var i = 0; i < 10; i++)
        {
            Assert.ThrowsAny<CryptographicException>(() => _cipher.Decrypt(record, "other"u8));
        }

        Assert.Equal(1, _cipher.PooledCount);
        Assert.Equal(Plaintext, _cipher.Decrypt(record, Ad));
    }

    [Fact]
    public void After_dispose_the_pool_is_empty_and_every_call_throws()
    {
        var record = _cipher.Encrypt(Plaintext, Ad);
        Assert.Equal(1, _cipher.PooledCount);

        _cipher.Dispose();
        _cipher.Dispose();

        Assert.Equal(0, _cipher.PooledCount);
        Assert.Throws<ObjectDisposedException>(() => _cipher.Encrypt(Plaintext, Ad));
        Assert.Throws<ObjectDisposedException>(() => _cipher.Decrypt(record, Ad));
    }

    [Fact]
    public void Dispose_wipes_the_key()
    {
        var key = (byte[])typeof(RecordCipher)
            .GetField("_key", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(_cipher)!;
        Assert.Contains(key, b => b != 0);

        _cipher.Dispose();

        Assert.All(key, b => Assert.Equal(0, b));
    }

    [Fact]
    public async Task Dispose_while_other_threads_work_lets_them_finish_or_throw_disposed()
    {
        using var start = new Barrier(5);
        var workers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            start.SignalAndWait();
            for (var i = 0; i < 2_000; i++)
            {
                try
                {
                    var record = _cipher.Encrypt(Plaintext, Ad);
                    Assert.Equal(Plaintext, _cipher.Decrypt(record, Ad));
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
            }
        })).ToArray();

        start.SignalAndWait();
        await Task.Delay(5);
        _cipher.Dispose();

        await Task.WhenAll(workers);
        Assert.Equal(0, _cipher.PooledCount);
    }

    [Fact]
    public void Parallel_writes_across_many_nonce_blocks_never_share_a_nonce()
    {
        var nonces = new string[5_000];
        Parallel.For(0, nonces.Length, i => nonces[i] = Convert.ToHexString(_cipher.Encrypt(Plaintext, Ad).Nonce));

        Assert.Equal(nonces.Length, nonces.Distinct().Count());
        Assert.DoesNotContain(new string('0', RecordCipher.NonceSize * 2), nonces);
    }

    [Fact]
    public void Dispose_wipes_the_unused_nonces()
    {
        _cipher.Encrypt(Plaintext, Ad);
        var block = (byte[])typeof(RecordCipher)
            .GetField("_nonceBlock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(_cipher)!;
        Assert.Contains(block, b => b != 0);

        _cipher.Dispose();

        Assert.All(block, b => Assert.Equal(0, b));
    }

    private static byte[] AdFor(int i) => System.Text.Encoding.UTF8.GetBytes($"neapnote/v1/health_sample|{i}");
}
