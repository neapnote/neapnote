using Neapnote.Core.Settings;
using Neapnote.Ui.Theme;

namespace Neapnote.Ui.Tests;

public class ThemeAttributesTests
{
    [Theory]
    [InlineData(ThemeChoice.System, "system")]
    [InlineData(ThemeChoice.Dark, "dark")]
    [InlineData(ThemeChoice.Light, "light")]
    public void Maps_to_the_css_value(ThemeChoice theme, string expected)
    {
        Assert.Equal(expected, theme.ToCssValue());
    }

    [Theory]
    [InlineData(FontChoice.Nunito, "nunito", "Nunito")]
    [InlineData(FontChoice.Atkinson, "atkinson", "Atkinson Hyperlegible Next")]
    [InlineData(FontChoice.Figtree, "figtree", "Figtree")]
    public void Fonts_map_to_css_value_and_family(FontChoice font, string value, string family)
    {
        Assert.Equal(value, font.ToCssValue());
        Assert.Equal(family, font.ToFamilyName());
    }

    [Fact]
    public void Every_font_is_declared_in_the_stylesheet_and_bundled()
    {
        var css = File.ReadAllText(FindStylesheet());

        Assert.All(Enum.GetValues<FontChoice>(), font =>
        {
            Assert.Contains($"font-family: \"{font.ToFamilyName()}\"", css);
            Assert.Contains($"fonts/{font.ToCssValue()}-latin.woff2", css);
        });
    }

    [Fact]
    public void Base_font_size_is_set_on_html_only()
    {
        // A rem-based size on body as well would scale twice and make "Large text" far too large.
        var css = File.ReadAllText(FindStylesheet());

        var shared = System.Text.RegularExpressions.Regex.Match(css, @"html,\s*body\s*\{[^}]*\}").Value;

        Assert.NotEmpty(shared);
        Assert.DoesNotContain("font-size", shared);
        Assert.Matches(@"html\s*\{[^}]*font-size:\s*var\(--font-size-base\)", css);
    }

    [Theory]
    [InlineData(WallpaperChoice.None, "none")]
    [InlineData(WallpaperChoice.Dusk, "dusk")]
    [InlineData(WallpaperChoice.Mist, "mist")]
    [InlineData(WallpaperChoice.Dawn, "dawn")]
    [InlineData(WallpaperChoice.Custom, "custom")]
    public void Wallpapers_map_to_the_css_value(WallpaperChoice wallpaper, string expected)
    {
        Assert.Equal(expected, wallpaper.ToCssValue());
    }

    [Fact]
    public void Every_wallpaper_has_a_tint_and_a_preview_in_the_stylesheet()
    {
        var css = File.ReadAllText(FindStylesheet());

        Assert.All(
            Enum.GetValues<WallpaperChoice>().Where(w => w != WallpaperChoice.None),
            wallpaper =>
            {
                Assert.Contains($":root[data-wallpaper=\"{wallpaper.ToCssValue()}\"]", css);
                Assert.Contains($"[data-swatch=\"{wallpaper.ToCssValue()}\"]", css);
            });
    }

    [Fact]
    public void Wallpapers_do_not_animate()
    {
        var css = File.ReadAllText(FindStylesheet());
        var start = css.IndexOf("Wallpapers: two soft glows", StringComparison.Ordinal);
        var block = css[start..css.IndexOf("h1 {", start, StringComparison.Ordinal)];

        Assert.DoesNotContain("animation", block);
        Assert.DoesNotContain("transition", block);
    }

    [Fact]
    public void Every_theme_has_a_css_rule()
    {
        var css = File.ReadAllText(FindStylesheet());

        Assert.All(
            Enum.GetValues<ThemeChoice>().Where(t => t != ThemeChoice.Dark),
            theme => Assert.Contains($"[data-theme=\"{theme.ToCssValue()}\"]", css));
    }

    private static string FindStylesheet()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Neapnote.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? throw new FileNotFoundException("Neapnote.slnx"),
            "src", "Neapnote.Ui", "wwwroot", "css", "app.css");
    }
}
