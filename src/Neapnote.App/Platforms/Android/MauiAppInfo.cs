namespace Neapnote.App;

/// <summary>
/// The display version of the installed package (<c>ApplicationDisplayVersion</c>). The interface is named in full
/// because MAUI has an <c>IAppInfo</c> of its own.
/// </summary>
internal sealed class MauiAppInfo : Neapnote.Core.Platform.IAppInfo
{
    public string? Version => AppInfo.Current.VersionString is { Length: > 0 } version ? version : null;
}
