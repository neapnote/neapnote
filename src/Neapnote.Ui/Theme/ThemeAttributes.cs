using Neapnote.Core.Settings;

namespace Neapnote.Ui.Theme;

public static class ThemeAttributes
{
    /// <summary>The value of <c>data-theme</c> on the root element that <c>app.css</c> reacts to.</summary>
    public static string ToCssValue(this ThemeChoice theme) => theme switch
    {
        ThemeChoice.System => "system",
        ThemeChoice.Dark => "dark",
        ThemeChoice.Light => "light",
        _ => throw new ArgumentOutOfRangeException(nameof(theme)),
    };

    /// <summary>The value of <c>data-font</c> on the root element.</summary>
    public static string ToCssValue(this FontChoice font) => font switch
    {
        FontChoice.Nunito => "nunito",
        FontChoice.Atkinson => "atkinson",
        FontChoice.Figtree => "figtree",
        _ => throw new ArgumentOutOfRangeException(nameof(font)),
    };

    /// <summary>The CSS family name declared in <c>app.css</c>; used to show each font in its own face.</summary>
    public static string ToFamilyName(this FontChoice font) => font switch
    {
        FontChoice.Nunito => "Nunito",
        FontChoice.Atkinson => "Atkinson Hyperlegible Next",
        FontChoice.Figtree => "Figtree",
        _ => throw new ArgumentOutOfRangeException(nameof(font)),
    };

    /// <summary>The value of <c>data-wallpaper</c> on the root element, and of the preview swatches.</summary>
    public static string ToCssValue(this WallpaperChoice wallpaper) => wallpaper switch
    {
        WallpaperChoice.None => "none",
        WallpaperChoice.Dusk => "dusk",
        WallpaperChoice.Mist => "mist",
        WallpaperChoice.Dawn => "dawn",
        WallpaperChoice.Custom => "custom",
        _ => throw new ArgumentOutOfRangeException(nameof(wallpaper)),
    };
}
