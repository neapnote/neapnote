namespace Neapnote.Core.Storage;

/// <summary>
/// The platform key store failed in a way that may be temporary (even after one retry). Nothing was changed or
/// deleted; opening the database again later may succeed. The message carries no details.
/// </summary>
public sealed class KeyStoreUnavailableException()
    : Exception("The platform key store is currently unavailable.");
