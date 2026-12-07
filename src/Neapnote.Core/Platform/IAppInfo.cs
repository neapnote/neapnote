namespace Neapnote.Core.Platform;

/// <summary>Facts about the installed app that only the host knows, shown on the about page.</summary>
public interface IAppInfo
{
    /// <summary>The version people see in the store, e.g. <c>1.0.0</c>; <c>null</c> when the host has none.</summary>
    string? Version { get; }
}

/// <summary>Default for hosts without an installed version; the about page then leaves the line out.</summary>
public sealed class NoAppInfo : IAppInfo
{
    public string? Version => null;
}
