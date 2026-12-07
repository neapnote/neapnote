using Neapnote.Core.Settings;
using Neapnote.Ui.Theme;

namespace Neapnote.Ui.Tests.Theme;

public class AppearanceValuesTests
{
    private static readonly AppPreferences Light = AppPreferences.Default with
    {
        Theme = ThemeChoice.Light, Font = FontChoice.Figtree, LargeText = true, Wallpaper = WallpaperChoice.Custom,
    };

    [Fact]
    public void The_values_are_the_css_values_of_the_preferences()
    {
        var values = AppearanceValues.From(Light with { Wallpaper = WallpaperChoice.Dusk }, "de", hasPicture: false);

        Assert.Equal(new AppearanceValues("light", "figtree", true, "de", "dusk"), values);
    }

    [Fact]
    public void An_own_picture_shows_only_once_it_is_there()
    {
        Assert.Equal("none", AppearanceValues.From(Light, "en", hasPicture: false).Wallpaper);
        Assert.Equal("custom", AppearanceValues.From(Light, "en", hasPicture: true).Wallpaper);
    }
}
