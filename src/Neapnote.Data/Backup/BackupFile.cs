using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Backup;

namespace Neapnote.Data.Backup;

/// <summary>
/// Writes and reads <c>.neapbak</c> files. Key derivation runs on the thread pool so the UI stays responsive; the
/// caller shows a waiting state. Reading returns the unvalidated document: pass it to <see cref="BackupValidator"/>.
/// </summary>
public sealed class BackupFile(ILogger<BackupFile> logger)
{
    /// <summary>The plain JSON limit of written files; only tests lower it.</summary>
    internal int MaxPlainBytes { get; init; } = BackupFormat.MaxDecompressedBytes;

    public Task<byte[]> WriteAsync(BackupContent content, string passphrase, CancellationToken cancellationToken = default) =>
        WriteAsync(content, passphrase, BackupFormat.DefaultIterations, cancellationToken);

    internal Task<byte[]> WriteAsync(BackupContent content, string passphrase, int iterations,
        CancellationToken cancellationToken)
    {
        if (!PassphraseRules.IsAcceptable(passphrase))
        {
            throw new ArgumentException("The passphrase is too short.", nameof(passphrase));
        }

        if ((content.Entries?.Count ?? 0) > BackupFormat.MaxEntries
            || (content.HealthSamples?.Count ?? 0) > BackupFormat.MaxHealthSamples
            || (content.HealthDays?.Count ?? 0) > BackupFormat.MaxHealthDays)
        {
            throw new BackupException(BackupFailure.TooLarge);
        }

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var started = Stopwatch.GetTimestamp();
            // Straight into the compressor: a year of raw health values would be ~120 MiB as one buffer.
            var file = BackupContainer.Encrypt(plain => BackupDocument.Serialize(content, plain), passphrase, iterations,
                MaxPlainBytes);
            logger.Written(file.Length, iterations, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return file;
        }, cancellationToken);
    }

    // Writing enforces the limits of reading (entry counts, 256 MiB plain, 64 MiB file) and fails with
    // BackupFailure.TooLarge before anything is offered to the user.

    /// <exception cref="BackupException">Not a backup, too new, damaged, or wrong passphrase.</exception>
    public Task<BackupContent> ReadAsync(byte[] file, string passphrase, CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var started = Stopwatch.GetTimestamp();
            try
            {
                var iterations = BackupContainer.ReadIterations(file);
                var content = BackupContainer.Decrypt(file, passphrase, BackupDocument.Deserialize);
                logger.Read(file.Length, iterations, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                return content;
            }
            catch (BackupException ex)
            {
                logger.ReadFailed(ex.Failure);
                throw;
            }
        }, cancellationToken);
}
