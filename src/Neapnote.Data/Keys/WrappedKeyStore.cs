using Microsoft.Extensions.Logging;
using Neapnote.Core.Platform;
using Neapnote.Core.Storage;

namespace Neapnote.Data.Keys;

/// <summary>
/// <see cref="ISecureKeyStore"/> for the data key: a file holds the key wrapped by a platform key.
/// It never deletes anything, never overwrites an existing file and never creates a replacement for an existing
/// key on its own. Only an explicit recovery (<see cref="PrepareNewKeyAsync"/>, after the caller moved the old files
/// aside) lets the next data key use a new wrapping-key generation; the old wrapping key is never touched.
/// Whether the database already holds records is decided by <see cref="NeapnoteDatabase"/>.
/// </summary>
public sealed class WrappedKeyStore(string filePath, IKeyWrapper wrapper, ILogger<WrappedKeyStore> logger)
    : IRenewableKeyStore
{
    /// <summary>Recoveries per installation that are supported; each one uses a new generation.</summary>
    internal const int MaxGenerations = 64;

    /// <summary>The scan stops after this many missing generations in a row (a fresh install asks only a few times).</summary>
    private const int GapTolerance = 4;

    private int? _pendingGeneration;

    public IReadOnlyList<string> KeyFiles => [filePath];

    public Task PrepareNewKeyAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            // At least generation 2: generation 1 is the original and is never created anew, even if it was lost.
            var next = Math.Max(2, HighestGeneration() + 1);
            if (next > MaxGenerations)
            {
                throw new InvalidOperationException("No wrapping key generation left.");
            }

            Call(() =>
            {
                wrapper.EnsureWrappingKey(next);
                return true;
            });
            _pendingGeneration = next;
        }, cancellationToken);

    public Task<byte[]?> GetAsync(string name, CancellationToken cancellationToken = default)
    {
        RequireDataKeyName(name);
        return Task.Run(() => Get(), cancellationToken);
    }

    public Task SetAsync(string name, byte[] value, CancellationToken cancellationToken = default)
    {
        RequireDataKeyName(name);
        return Task.Run(() => Set(value), cancellationToken);
    }

    public Task RemoveAsync(string name, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The data key is never removed.");

    private byte[]? Get()
    {
        if (!File.Exists(filePath))
        {
            return null;
        }

        var content = DataKeyFile.Read(File.ReadAllBytes(filePath));
        if (content is null)
        {
            logger.WrappedKeyUnusable(KeyProblem.BadFormat);
            throw new KeyMismatchException(KeyMismatchReason.KeyInvalid);
        }

        if (!Call(() => wrapper.WrappingKeyExists(content.Generation)))
        {
            logger.WrappedKeyUnusable(KeyProblem.WrappingKeyMissing);
            throw new KeyMismatchException(KeyMismatchReason.KeyStoreInconsistent);
        }

        return Call(() => wrapper.Unwrap(content.Key, DataKeyFile.AssociatedDataFor(content.Generation), content.Generation));
    }

    private void Set(byte[] value)
    {
        if (File.Exists(filePath))
        {
            throw new InvalidOperationException("A wrapped data key already exists and is never replaced.");
        }

        // An existing wrapping key without a file (first start or a recovery interrupted) is reused: the newest
        // generation that exists. It is only used, never replaced or deleted.
        var generation = _pendingGeneration ?? Math.Max(1, HighestGeneration());
        Call(() =>
        {
            wrapper.EnsureWrappingKey(generation);
            return true;
        });
        var wrapped = Call(() => wrapper.Wrap(value, DataKeyFile.AssociatedDataFor(generation), generation));
        AtomicFile.WriteNew(filePath, DataKeyFile.Encode(wrapped, generation));
        _pendingGeneration = null;
        logger.WrappedKeyStored();
    }

    /// <summary>
    /// The newest wrapping-key generation that exists, 0 if there is none. Gaps are possible (a platform key can be
    /// lost), so all generations up to <see cref="MaxGenerations"/> are looked at; a lost generation is never
    /// created again under its old name. Up to <see cref="GapTolerance"/> missing generations in a row are skipped.
    /// </summary>
    private int HighestGeneration()
    {
        var highest = 0;
        for (var generation = 1; generation <= MaxGenerations && generation - highest <= GapTolerance; generation++)
        {
            var g = generation;
            if (Call(() => wrapper.WrappingKeyExists(g)))
            {
                highest = generation;
            }
        }

        return highest;
    }

    /// <summary>Runs a wrapper call; a temporary failure is retried once, then reported without changing anything.</summary>
    private T Call<T>(Func<T> action)
    {
        try
        {
            return Run(action);
        }
        catch (KeyWrapException ex) when (ex.Failure == KeyWrapFailure.Unavailable)
        {
            logger.KeyStoreRetry(ex.GetType().Name);
        }

        try
        {
            return Run(action);
        }
        catch (KeyWrapException ex) when (ex.Failure == KeyWrapFailure.Unavailable)
        {
            logger.KeyStoreUnavailable(ex.GetType().Name);
            throw new KeyStoreUnavailableException();
        }
    }

    private T Run<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (KeyWrapException ex) when (ex.Failure == KeyWrapFailure.Invalid)
        {
            logger.WrappedKeyUnusable(KeyProblem.WrapperRejected);
            throw new KeyMismatchException(KeyMismatchReason.KeyInvalid);
        }
    }

    private static void RequireDataKeyName(string name)
    {
        if (name != NeapnoteDatabase.DataKeyName)
        {
            throw new ArgumentException("Only the data key can be stored here.", nameof(name));
        }
    }
}
