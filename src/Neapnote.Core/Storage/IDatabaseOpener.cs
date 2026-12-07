namespace Neapnote.Core.Storage;

/// <summary>
/// Opens the encrypted database at app start (migrations, data key). Repeated calls retry after a temporary
/// failure and return at once once it has succeeded. It throws <see cref="KeyMismatchException"/>,
/// <see cref="KeyStoreUnavailableException"/> or <see cref="UnsupportedSchemaException"/> and never deletes data.
/// </summary>
public interface IDatabaseOpener
{
    Task OpenAsync(CancellationToken cancellationToken = default);
}
