namespace Neapnote.Core.Platform;

/// <summary>
/// Opens one of the project's own addresses in the browser or the mail app, on an explicit tap. Implementations open
/// only what <see cref="ExternalLinkGuard"/> allows; the app's own view never navigates away.
/// </summary>
public interface IExternalLinkService
{
    bool IsAvailable { get; }

    /// <summary>Returns <c>false</c> when the address is not allowed or no app could open it.</summary>
    Task<bool> OpenAsync(Uri address, CancellationToken cancellationToken = default);
}

/// <summary>Default for hosts that cannot open other apps: addresses stay plain text.</summary>
public sealed class NoExternalLinkService : IExternalLinkService
{
    public bool IsAvailable => false;

    public Task<bool> OpenAsync(Uri address, CancellationToken cancellationToken = default) => Task.FromResult(false);
}
