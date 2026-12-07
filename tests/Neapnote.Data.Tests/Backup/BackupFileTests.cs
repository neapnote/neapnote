using System.Buffers.Binary;
using System.Text;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Backup;
using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Data.Backup;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Backup;

public class BackupFileTests
{
    private const string Passphrase = "correct-horse-battery-staple";
    private const int FastIterations = BackupFormat.MinIterations;
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);

    private readonly CapturingLoggerFactory _logs = new();
    private readonly BackupFile _backup;

    public BackupFileTests()
    {
        _backup = new BackupFile(_logs.CreateLogger<BackupFile>());
    }

    private static BackupContent Content() =>
        BackupDocument.Create(Now, "1.0", Sentinels.Entries(new FakeClock(Now)),
            new Dictionary<string, string> { ["app.preferences"] = Sentinels.SettingValue }, includeWallpaper: false);

    private Task<byte[]> Write(string passphrase = Passphrase) =>
        _backup.WriteAsync(Content(), passphrase, FastIterations, CancellationToken.None);

    [Fact]
    public async Task Roundtrip_restores_entries_and_settings()
    {
        var file = await Write();

        var data = BackupValidator.Validate(await _backup.ReadAsync(file, Passphrase));

        Assert.Equal(Sentinels.Entries(new FakeClock(Now)).Count, data.Entries.Count);
        Assert.Contains(data.Entries, e => e.Payload is NotePayload { Text: Sentinels.NoteText });
        Assert.Equal(Sentinels.SettingValue, data.Settings["app.preferences"]);
    }

    [Fact]
    public async Task Header_layout_follows_the_format()
    {
        var file = await Write();

        Assert.Equal("NPBK", Encoding.ASCII.GetString(file, 0, 4));
        Assert.Equal(1, file[4]);
        Assert.Equal(1, file[5]);
        Assert.Equal(FastIterations, BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(6)));
    }

    [Fact]
    public async Task Two_files_of_the_same_content_differ()
    {
        Assert.NotEqual(await Write(), await Write());
    }

    [Fact]
    public async Task File_contains_no_plaintext()
    {
        var file = await Write();

        foreach (var sentinel in Sentinels.All)
        {
            Assert.False(file.AsSpan().IndexOf(Encoding.UTF8.GetBytes(sentinel)) >= 0);
        }
    }

    [Fact]
    public async Task Wrong_passphrase_fails()
    {
        var file = await Write();

        var ex = await Assert.ThrowsAsync<BackupException>(() => _backup.ReadAsync(file, "another-passphrase-x"));

        Assert.Equal(BackupFailure.WrongPassphraseOrDamaged, ex.Failure);
    }

    [Theory]
    [InlineData(6)]   // iterations (header is associated data and part of the key derivation)
    [InlineData(12)]  // salt
    [InlineData(28)]  // nonce
    [InlineData(45)]  // ciphertext
    [InlineData(-1)]  // tag
    public async Task Modified_file_fails(int index)
    {
        var file = await Write();
        var i = index < 0 ? file.Length + index : index;
        if (i == 6)
        {
            // Keep the iteration count in the accepted range so the failure comes from the tag.
            BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(6), FastIterations + 1);
        }
        else
        {
            file[i] ^= 0x01;
        }

        var ex = await Assert.ThrowsAsync<BackupException>(() => _backup.ReadAsync(file, Passphrase));

        Assert.Equal(BackupFailure.WrongPassphraseOrDamaged, ex.Failure);
    }

    [Fact]
    public async Task Truncated_file_fails()
    {
        var file = await Write();

        await Assert.ThrowsAsync<BackupException>(() => _backup.ReadAsync(file[..^1], Passphrase));
        var ex = await Assert.ThrowsAsync<BackupException>(() => _backup.ReadAsync(file[..20], Passphrase));
        Assert.Equal(BackupFailure.NotABackup, ex.Failure);
    }

    [Fact]
    public async Task Foreign_file_is_not_a_backup()
    {
        var ex = await Assert.ThrowsAsync<BackupException>(() =>
            _backup.ReadAsync(new byte[200], Passphrase));

        Assert.Equal(BackupFailure.NotABackup, ex.Failure);
    }

    [Fact]
    public async Task Newer_container_version_is_rejected()
    {
        var file = await Write();
        file[4] = BackupFormat.ContainerVersion + 1;

        var ex = await Assert.ThrowsAsync<BackupException>(() => _backup.ReadAsync(file, Passphrase));

        Assert.Equal(BackupFailure.UnsupportedVersion, ex.Failure);
    }

    [Fact]
    public async Task Newer_kdf_is_rejected()
    {
        var file = await Write();
        file[5] = BackupFormat.KdfPbkdf2Sha256 + 1;

        var ex = await Assert.ThrowsAsync<BackupException>(() => _backup.ReadAsync(file, Passphrase));

        Assert.Equal(BackupFailure.UnsupportedVersion, ex.Failure);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(BackupFormat.MinIterations - 1)]
    [InlineData(BackupFormat.MaxIterations + 1)]
    [InlineData(int.MaxValue)]
    [InlineData(-5)]
    public async Task Iterations_outside_the_range_are_rejected_before_deriving_a_key(int iterations)
    {
        var file = await Write();
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(6), iterations);

        var ex = await Assert.ThrowsAsync<BackupException>(() => _backup.ReadAsync(file, Passphrase));

        Assert.Equal(BackupFailure.InvalidParameters, ex.Failure);
    }

    [Fact]
    public async Task Writing_with_too_few_iterations_is_refused()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _backup.WriteAsync(Content(), Passphrase, BackupFormat.MinIterations - 1, CancellationToken.None));
    }

    [Fact]
    public async Task Short_passphrase_is_refused_when_writing()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Write("short"));
    }

    [Fact]
    public async Task Passphrase_is_normalized_to_nfc()
    {
        var composed = "pässwörd-für-backup";
        var decomposed = composed.Normalize(NormalizationForm.FormD);
        var file = await Write(composed);

        var content = await _backup.ReadAsync(file, decomposed);

        Assert.NotNull(content);
    }

    [Fact]
    public async Task Oversized_file_is_rejected()
    {
        var big = new byte[BackupFormat.MaxFileBytes + 1];

        var ex = await Assert.ThrowsAsync<BackupException>(() => _backup.ReadAsync(big, Passphrase));

        Assert.Equal(BackupFailure.TooLarge, ex.Failure);
    }

    [Fact]
    public async Task Oversized_stream_is_rejected_while_reading()
    {
        await using var stream = new ZeroStream(BackupFormat.MaxFileBytes + 1L);

        var ex = await Assert.ThrowsAsync<BackupException>(() => BackupFormat.ReadFileAsync(stream));

        Assert.Equal(BackupFailure.TooLarge, ex.Failure);
    }

    [Fact]
    public void Writing_refuses_content_that_reading_would_reject()
    {
        var json = new byte[1000];

        var plain = Assert.Throws<BackupException>(() =>
            BackupContainer.Encrypt(json, Passphrase, FastIterations, maxPlainBytes: 999));
        var file = Assert.Throws<BackupException>(() =>
            BackupContainer.Encrypt(json, Passphrase, FastIterations, maxFileBytes: 50));

        Assert.Equal(BackupFailure.TooLarge, plain.Failure);
        Assert.Equal(BackupFailure.TooLarge, file.Failure);
        // At the limit it still works and the result can be read back.
        var ok = BackupContainer.Encrypt(json, Passphrase, FastIterations, maxPlainBytes: 1000);
        Assert.Equal(json, BackupContainer.Decrypt(ok, Passphrase));
    }

    [Fact]
    public void Reading_stops_at_the_plain_limit_while_streaming()
    {
        var json = Encoding.UTF8.GetBytes($$"""{"formatVersion":1,"createdUtc":"2026-11-02T10:00:00+00:00","appVersion":"{{new string('x', 5000)}}"}""");
        var file = BackupContainer.Encrypt(json, Passphrase, FastIterations);

        // The bounded stream's failure must reach the caller as it is, not as malformed JSON.
        var ex = Assert.Throws<BackupException>(() =>
            BackupContainer.Decrypt(file, Passphrase, BackupDocument.Deserialize, maxPlainBytes: 4096));

        Assert.Equal(BackupFailure.TooLarge, ex.Failure);
        Assert.Equal(1, BackupContainer.Decrypt(file, Passphrase, BackupDocument.Deserialize).FormatVersion);
    }

    [Fact]
    public void Writing_stops_at_the_plain_limit_while_streaming()
    {
        var ex = Assert.Throws<BackupException>(() => BackupContainer.Encrypt(
            plain => BackupDocument.Serialize(Content(), plain), Passphrase, FastIterations, maxPlainBytes: 100));

        Assert.Equal(BackupFailure.TooLarge, ex.Failure);
    }

    [Fact]
    public async Task Roundtrip_keeps_health_samples_and_days()
    {
        var start = new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);
        var sample = new HealthSample("hc-record-1", HealthDataKind.HeartRate, "com.example.watch", new DateOnly(2026, 11, 1),
            start, start.AddMinutes(2), new HealthPayload
            {
                Points = [new HealthPoint(start, 61), new HealthPoint(start.AddMinutes(1), 64)],
                StartOffsetSeconds = 3600,
                EndOffsetSeconds = 3600,
            });
        var day = new HealthDay(new DateOnly(2024, 3, 5)) { Steps = new HealthValue(4321, "com.example.watch") };
        var content = Content() with
        {
            HealthSamples = [BackupDocument.ToBackupSample(sample)],
            HealthDays = [BackupDocument.ToBackupDay(day)],
        };

        var file = await _backup.WriteAsync(content, Passphrase, FastIterations, CancellationToken.None);
        var data = BackupValidator.Validate(await _backup.ReadAsync(file, Passphrase));

        Assert.Equal(sample, Assert.Single(data.HealthSamples));
        Assert.Equal(day, Assert.Single(data.HealthDays));
    }

    [Fact]
    public async Task Writing_refuses_more_days_than_reading_accepts()
    {
        var day = BackupDocument.ToBackupDay(new HealthDay(new DateOnly(2026, 1, 1)) { Steps = new HealthValue(1, "x") });
        var content = Content() with { HealthDays = Enumerable.Repeat(day, BackupFormat.MaxHealthDays + 1).ToList() };

        var ex = await Assert.ThrowsAsync<BackupException>(() =>
            _backup.WriteAsync(content, Passphrase, FastIterations, CancellationToken.None));

        Assert.Equal(BackupFailure.TooLarge, ex.Failure);
    }

    [Fact]
    public async Task Writing_refuses_more_entries_than_reading_accepts()
    {
        var entry = BackupDocument.ToBackupEntry(Sentinels.Entries(new FakeClock(Now))[0]);
        var content = Content() with { Entries = Enumerable.Repeat(entry, BackupFormat.MaxEntries + 1).ToList() };

        var ex = await Assert.ThrowsAsync<BackupException>(() =>
            _backup.WriteAsync(content, Passphrase, FastIterations, CancellationToken.None));

        Assert.Equal(BackupFailure.TooLarge, ex.Failure);
    }

    [Fact]
    public async Task Cancelled_read_throws()
    {
        var file = await Write();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _backup.ReadAsync(file, Passphrase, cts.Token));
    }

    [Fact]
    public async Task Logs_contain_only_counts_and_failure_kinds()
    {
        var file = await Write();
        await _backup.ReadAsync(file, Passphrase);
        await Assert.ThrowsAsync<BackupException>(() => _backup.ReadAsync(file, "wrong-passphrase-here"));

        Assert.NotEmpty(_logs.Logs);
        Assert.All(_logs.Logs, log =>
        {
            Assert.Null(log.Exception);
            Assert.All(Sentinels.All.Append(Passphrase).Append("wrong-passphrase-here"), secret =>
            {
                Assert.DoesNotContain(secret, log.Message);
                Assert.DoesNotContain(log.StateValues, v => v?.Contains(secret) == true);
            });
        });
    }

    private sealed class ZeroStream : Stream
    {
        private readonly long _total;
        private long _left;

        public ZeroStream(long total)
        {
            _total = total;
            _left = total;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _total;
        public override long Position { get => _total - _left; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = (int)Math.Min(count, _left);
            _left -= n;
            return n;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
