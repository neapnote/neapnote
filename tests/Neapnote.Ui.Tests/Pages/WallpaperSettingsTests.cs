using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;
using Neapnote.Ui.Layout;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>The own wallpaper: choosing, replacing, removing, toning down, and how the shell receives it.</summary>
public class WallpaperSettingsTests : UiTestContext
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static readonly byte[] Picture = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];

    private readonly FakePicker _picker = new();

    public WallpaperSettingsTests() => Services.AddSingleton<IImagePickerService>(_picker);

    private WallpaperImageStore Pictures => Services.GetRequiredService<WallpaperImageStore>();

    private async Task<IRenderedComponent<AdvancedSettingsPage>> RenderPageAsync()
    {
        await Settings.EnsureLoadedAsync();
        var cut = Render<AdvancedSettingsPage>();
        cut.WaitForAssertion(() => Assert.NotNull(CustomTile(cut)), Timeout);
        return cut;
    }

    private static IElement? CustomTile(IRenderedComponent<AdvancedSettingsPage> cut) =>
        cut.FindAll("button[role=radio]").FirstOrDefault(b => b.TextContent.Contains("Own picture"));

    private static IElement Button(IRenderedComponent<AdvancedSettingsPage> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text);

    [Fact]
    public async Task Without_a_picker_there_is_no_own_picture_to_choose()
    {
        _picker.Available = false;
        await Settings.EnsureLoadedAsync();

        var cut = Render<AdvancedSettingsPage>();

        Assert.DoesNotContain("Own picture", cut.Markup);
    }

    [Fact]
    public async Task Choosing_the_own_picture_asks_for_one_stores_it_and_shows_it()
    {
        _picker.Next = Picture;
        var cut = await RenderPageAsync();

        CustomTile(cut)!.Click();

        cut.WaitForAssertion(() => Assert.Equal(WallpaperChoice.Custom, Settings.Current.Preferences.Wallpaper), Timeout);
        Assert.Equal(Picture, await Pictures.GetAsync());
        Assert.True(Repository.Contains("app.wallpaperImage"));
        cut.WaitForAssertion(() => Assert.Equal("true", CustomTile(cut)!.GetAttribute("aria-checked")), Timeout);
        Assert.NotNull(cut.Find("#wallpaper-dim"));
    }

    [Fact]
    public async Task Cancelling_the_picker_changes_nothing()
    {
        var cut = await RenderPageAsync();

        CustomTile(cut)!.Click();

        cut.WaitForAssertion(() => Assert.Equal(1, _picker.Calls), Timeout);
        Assert.Equal(WallpaperChoice.None, Settings.Current.Preferences.Wallpaper);
        Assert.Null(await Pictures.GetAsync());
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public async Task An_unreadable_file_shows_a_calm_note_and_stores_nothing()
    {
        _picker.Fail = new ImageUnreadableException("test");
        var cut = await RenderPageAsync();

        CustomTile(cut)!.Click();

        cut.WaitForAssertion(() => Assert.Contains("could not be opened", cut.Find("[role=alert]").TextContent), Timeout);
        Assert.Equal(WallpaperChoice.None, Settings.Current.Preferences.Wallpaper);
        Assert.False(Repository.Contains("app.wallpaperImage"));
    }

    [Fact]
    public async Task A_stored_picture_is_chosen_again_without_asking()
    {
        await Pictures.SetAsync(Picture);
        var cut = await RenderPageAsync();

        CustomTile(cut)!.Click();

        cut.WaitForAssertion(() => Assert.Equal(WallpaperChoice.Custom, Settings.Current.Preferences.Wallpaper), Timeout);
        Assert.Equal(0, _picker.Calls);
    }

    [Fact]
    public async Task Removing_deletes_the_picture_and_returns_to_the_plain_background()
    {
        await Pictures.SetAsync(Picture);
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Wallpaper = WallpaperChoice.Custom });
        var cut = await RenderPageAsync();

        cut.WaitForAssertion(() => Button(cut, "Remove picture").Click(), Timeout);

        cut.WaitForAssertion(() => Assert.Equal(WallpaperChoice.None, Settings.Current.Preferences.Wallpaper), Timeout);
        Assert.False(Repository.Contains("app.wallpaperImage"));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#wallpaper-dim")), Timeout);
    }

    [Fact]
    public async Task Replacing_stores_the_new_picture()
    {
        await Pictures.SetAsync(Picture);
        byte[] next = [0xFF, 0xD8, 0xFF, 0xE1, 9, 9];
        _picker.Next = next;
        var cut = await RenderPageAsync();

        cut.WaitForAssertion(() => Button(cut, "Choose another picture").Click(), Timeout);

        cut.WaitForAssertion(async () => Assert.Equal(next, await Pictures.GetAsync()), Timeout);
        Assert.Equal(WallpaperChoice.Custom, Settings.Current.Preferences.Wallpaper);
    }

    [Fact]
    public async Task The_dimming_is_stored_in_steps()
    {
        await Pictures.SetAsync(Picture);
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Wallpaper = WallpaperChoice.Custom });
        var cut = await RenderPageAsync();

        cut.WaitForAssertion(() => cut.Find("#wallpaper-dim").Input("80"), Timeout);

        cut.WaitForAssertion(() => Assert.Equal(80, Settings.Current.Preferences.WallpaperDim), Timeout);
        Assert.Equal("40", cut.Find("#wallpaper-dim").GetAttribute("min"));
        Assert.Equal("90", cut.Find("#wallpaper-dim").GetAttribute("max"));
    }

    [Fact]
    public async Task The_dimming_slider_takes_touch_only_through_its_gesture_surface()
    {
        await Pictures.SetAsync(Picture);
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Wallpaper = WallpaperChoice.Custom });
        var cut = await RenderPageAsync();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#wallpaper-dim")), Timeout);
        var surface = cut.Find("#wallpaper-dim").Closest("[data-range-gesture]");
        Assert.NotNull(surface);
        Assert.Equal("8", surface.GetAttribute("data-range-inset"));
    }

    [Fact]
    public async Task Everything_for_the_own_picture_sits_in_its_own_card_below_its_tile()
    {
        await Pictures.SetAsync(Picture);
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Wallpaper = WallpaperChoice.Custom });
        var cut = await RenderPageAsync();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wallpaper-own__tools")), Timeout);
        var card = cut.Find(".wallpaper-own");
        Assert.Same(CustomTile(cut), card.QuerySelector("button[role=radio]"));
        Assert.NotNull(card.QuerySelector(".wallpaper-own__tools #wallpaper-dim"));
        Assert.Equal(
            ["Choose another picture", "Remove picture"],
            card.QuerySelectorAll(".wallpaper-own__action").Select(b => b.TextContent.Trim()));
        Assert.Contains("encrypted", card.TextContent);
        Assert.Equal(5, cut.Find(".wallpaper-choices").QuerySelectorAll("[role=radio]").Length);
    }

    [Fact]
    public async Task With_a_gradient_chosen_the_card_keeps_replace_and_remove_but_no_dimming()
    {
        await Pictures.SetAsync(Picture);
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Wallpaper = WallpaperChoice.Mist });
        var cut = await RenderPageAsync();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".wallpaper-own__action").Count), Timeout);
        Assert.Empty(cut.FindAll("#wallpaper-dim"));
        Assert.Equal("false", CustomTile(cut)!.GetAttribute("aria-checked"));
    }

    [Fact]
    public async Task Without_a_picture_the_card_is_only_the_tile()
    {
        var cut = await RenderPageAsync();

        Assert.Empty(cut.FindAll(".wallpaper-own__tools"));
        Assert.Contains("gallery or files", CustomTile(cut)!.TextContent);
    }

    [Fact]
    public async Task A_stored_picture_reaches_the_shell_while_a_gradient_is_chosen_for_the_thumbnail()
    {
        var shell = JSInterop.SetupModule("./_content/Neapnote.Ui/js/shell.js");
        shell.Mode = JSRuntimeMode.Loose;
        await Pictures.SetAsync(Picture);
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Wallpaper = WallpaperChoice.Dusk });

        var cut = Render<ThemeHost>();

        cut.WaitForAssertion(() => Assert.Equal("dusk", Assert.Single(shell.Invocations["apply"]).Arguments[4]), Timeout);
        Assert.Equal(Picture, Assert.Single(shell.Invocations["setPicture"]).Arguments[0]);
    }

    // --- shell ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_shell_gets_the_picture_and_the_dimming_once()
    {
        var shell = JSInterop.SetupModule("./_content/Neapnote.Ui/js/shell.js");
        shell.Mode = JSRuntimeMode.Loose;
        await Pictures.SetAsync(Picture);
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Wallpaper = WallpaperChoice.Custom, WallpaperDim = 70 });

        var cut = Render<ThemeHost>();

        cut.WaitForAssertion(() => Assert.Equal("custom", shell.Invocations["apply"].Last().Arguments[4]), Timeout);
        Assert.Equal(Picture, Assert.Single(shell.Invocations["setPicture"]).Arguments[0]);
        Assert.Equal(70, shell.Invocations["setPictureDim"].Last().Arguments[0]);

        await cut.InvokeAsync(() => Settings.UpdatePreferencesAsync(p => p with { WallpaperDim = 50 }));
        cut.WaitForAssertion(() => Assert.Equal(50, shell.Invocations["setPictureDim"].Last().Arguments[0]), Timeout);
        Assert.Single(shell.Invocations["setPicture"]);
    }

    [Fact]
    public async Task The_theme_is_set_before_the_picture_and_the_own_picture_only_once_it_is_there()
    {
        var shell = JSInterop.SetupModule("./_content/Neapnote.Ui/js/shell.js");
        shell.Mode = JSRuntimeMode.Loose;
        await Pictures.SetAsync(Picture);
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Theme = ThemeChoice.Light, Wallpaper = WallpaperChoice.Custom });

        var picture = shell.SetupVoid("setPicture", _ => true);

        var cut = Render<ThemeHost>();

        // While the picture is on its way, the theme is already set, with the plain background.
        cut.WaitForAssertion(() => Assert.Single(picture.Invocations), Timeout);
        var first = Assert.Single(shell.Invocations["apply"]);
        Assert.Equal("light", first.Arguments[0]);
        Assert.Equal("none", first.Arguments[4]);

        picture.SetVoidResult();

        cut.WaitForAssertion(() => Assert.Equal(2, shell.Invocations["apply"].Count), Timeout);
        Assert.Equal("custom", shell.Invocations["apply"][1].Arguments[4]);
    }

    [Fact]
    public async Task Without_a_stored_picture_the_shell_shows_the_plain_background()
    {
        var shell = JSInterop.SetupModule("./_content/Neapnote.Ui/js/shell.js");
        shell.Mode = JSRuntimeMode.Loose;
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Wallpaper = WallpaperChoice.Custom });

        Render<ThemeHost>();

        Assert.Equal("none", Assert.Single(shell.Invocations["apply"]).Arguments[4]);
        Assert.Null(Assert.Single(shell.Invocations["setPicture"]).Arguments[0]);
    }

    [Fact]
    public async Task Removing_the_picture_takes_it_off_the_shell()
    {
        var shell = JSInterop.SetupModule("./_content/Neapnote.Ui/js/shell.js");
        shell.Mode = JSRuntimeMode.Loose;
        await Pictures.SetAsync(Picture);
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Wallpaper = WallpaperChoice.Custom });
        var cut = Render<ThemeHost>();
        cut.WaitForAssertion(() => Assert.Single(shell.Invocations["setPicture"]), Timeout);

        await cut.InvokeAsync(() => Pictures.RemoveAsync());

        cut.WaitForAssertion(() => Assert.Null(shell.Invocations["setPicture"].Last().Arguments[0]), Timeout);
        Assert.Equal("none", shell.Invocations["apply"].Last().Arguments[4]);
    }

    private sealed class FakePicker : IImagePickerService
    {
        public bool Available { get; set; } = true;

        public byte[]? Next { get; set; }

        public Exception? Fail { get; set; }

        public int Calls { get; private set; }

        public bool IsAvailable => Available;

        public Task<byte[]?> PickAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            return Fail is not null ? Task.FromException<byte[]?>(Fail) : Task.FromResult(Next);
        }
    }
}
