using Microsoft.JSInterop;
using Neapnote.Core.Settings;

namespace Neapnote.Ui.Theme;

/// <summary>What <c>shell.js</c> puts on the root element: the data attributes that <c>app.css</c> reacts to.</summary>
public readonly record struct AppearanceValues(string Theme, string Font, bool LargeText, string Lang, string Wallpaper)
{
    /// <summary>
    /// An own picture that is not there (not loaded yet, missing or unreadable) shows the plain background; the choice
    /// itself stays.
    /// </summary>
    public static AppearanceValues From(AppPreferences preferences, string lang, bool hasPicture) => new(
        preferences.Theme.ToCssValue(),
        preferences.Font.ToCssValue(),
        preferences.LargeText,
        lang,
        (preferences.Wallpaper == WallpaperChoice.Custom && !hasPicture ? WallpaperChoice.None : preferences.Wallpaper)
            .ToCssValue());
}

/// <summary>
/// The one way to <c>shell.js</c>, shared by <c>StartupGate</c> (the stored look before the first page) and
/// <c>ThemeHost</c> (every change, and the own picture). Values that are already on the root element are not sent again.
/// Scoped, so it lives as long as the page; the module reference goes with it (not disposed: a scope may be disposed
/// synchronously, and the page's script side ends with the page anyway).
/// </summary>
public sealed class ShellAppearance(IJSRuntime js)
{
    private Task<IJSObjectReference>? _module;
    private AppearanceValues? _applied;
    private int? _dim;

    public async Task ApplyAsync(AppearanceValues values)
    {
        if (_applied == values)
        {
            return;
        }

        var module = await GetModuleAsync();
        await module.InvokeVoidAsync("apply", values.Theme, values.Font, values.LargeText, values.Lang, values.Wallpaper);
        _applied = values;
    }

    /// <summary>The JPEG bytes of the own picture, or null to take it away.</summary>
    public async Task SetPictureAsync(byte[]? picture)
    {
        var module = await GetModuleAsync();
        await module.InvokeVoidAsync("setPicture", picture);
    }

    public async Task SetPictureDimAsync(int percent)
    {
        if (_dim == percent)
        {
            return;
        }

        var module = await GetModuleAsync();
        await module.InvokeVoidAsync("setPictureDim", percent);
        _dim = percent;
    }

    private async Task<IJSObjectReference> GetModuleAsync()
    {
        _module ??= js.InvokeAsync<IJSObjectReference>("import", "./_content/Neapnote.Ui/js/shell.js").AsTask();
        try
        {
            return await _module;
        }
        catch
        {
            // A failed import (e.g. while the DevHost prerenders) is tried again next time.
            _module = null;
            throw;
        }
    }
}
