namespace Neapnote.Core.Platform;

/// <summary>
/// Hands backup files to the system save or share dialog and lets the person pick a file to import.
/// Implementations accept only names that pass <see cref="ShareGuard"/> and never leave a copy
/// in a cache: the file content is already encrypted, but nothing else may leave the app this way.
/// </summary>
public interface IFileShareService
{
    bool IsAvailable { get; }

    /// <summary>Opens the system save dialog. Returns <c>false</c> when the person cancels.</summary>
    /// <exception cref="ArgumentException"><paramref name="fileName"/> is not allowed by <see cref="ShareGuard"/>.</exception>
    Task<bool> SaveAsync(string fileName, byte[] content, CancellationToken cancellationToken = default);

    /// <summary>Offers the file via the system share dialog.</summary>
    /// <exception cref="ArgumentException"><paramref name="fileName"/> is not allowed by <see cref="ShareGuard"/>.</exception>
    Task ShareAsync(string fileName, byte[] content, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lets the person pick a file. The content is read directly from the source, without a cache copy. Returns
    /// <c>null</c> when the person cancels.
    /// </summary>
    Task<PickedFile?> PickAsync(CancellationToken cancellationToken = default);
}

public sealed class PickedFile(string fileName, Stream content) : IAsyncDisposable
{
    public string FileName { get; } = fileName;

    public Stream Content { get; } = content;

    public ValueTask DisposeAsync() => Content.DisposeAsync();
}

/// <summary>Default for hosts without file dialogs.</summary>
public sealed class NoFileShareService : IFileShareService
{
    public bool IsAvailable => false;

    public Task<bool> SaveAsync(string fileName, byte[] content, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public Task ShareAsync(string fileName, byte[] content, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<PickedFile?> PickAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<PickedFile?>(null);
}
