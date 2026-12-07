using Neapnote.Core.Platform;

namespace Neapnote.DevHost.Platform;

/// <summary>
/// The browser build has no store version; its assembly version would read as a release, so it says "dev".
/// </summary>
internal sealed class DevAppInfo : IAppInfo
{
    public string? Version => "dev";
}
