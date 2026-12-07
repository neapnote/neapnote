using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Platform;
using Neapnote.Core.Storage;
using Neapnote.Ui.Layout;
using Neapnote.Ui.Localization;

namespace Neapnote.Ui.Tests.Localization;

/// <summary>The start shows the chosen language before the encrypted settings are open; the system language is English.</summary>
public class StartupCultureHintTests : UiTestContext
{
    private readonly FakeHint _hint = new();
    private readonly HeldOpener _opener = new();

    public StartupCultureHintTests()
    {
        Services.AddSingleton<IStartupCultureHint>(_hint);
        Services.AddSingleton<IDatabaseOpener>(_opener);
    }

    private CultureService Culture => Services.GetRequiredService<CultureService>();

    private IRenderedComponent<StartupGate> RenderGate() =>
        RenderWithRendererInfo<StartupGate>(p => p.Add(g => g.ChildContent,
            (RenderFragment)(b => b.AddMarkupContent(0, "<p id=\"app\">app</p>"))));

    [Fact]
    public void The_loading_screen_uses_the_hinted_language()
    {
        _hint.Stored = "de";

        var cut = RenderGate();

        Assert.Equal("de", Culture.Current.Name);
        Assert.Contains("geöffnet", cut.Find(".startup-loading [role=status]").TextContent);
    }

    [Fact]
    public void Without_a_hint_the_loading_screen_uses_the_system_language()
    {
        var cut = RenderGate();

        Assert.Equal("en", Culture.Current.Name);
        Assert.DoesNotContain("geöffnet", cut.Find(".startup-loading [role=status]").TextContent);
    }

    [Theory]
    [InlineData("xx")]
    [InlineData("not a culture")]
    public void An_unsupported_or_damaged_hint_falls_back_to_the_system_language(string stored)
    {
        _hint.Stored = stored;

        Assert.Equal("en", Culture.Current.Name);
    }

    [Fact]
    public async Task The_loaded_choice_wins_over_the_hint_and_replaces_it()
    {
        _hint.Stored = "de";
        await Repository.SetAsync("app.preferences", """{"culture":"en","theme":"Dark","font":"Nunito"}""");
        Assert.Equal("de", Culture.Current.Name);

        await Settings.EnsureLoadedAsync();

        Assert.Equal("en", Culture.Current.Name);
        Assert.Equal(["en"], _hint.Writes);
    }

    [Fact]
    public async Task A_change_of_the_language_is_written_to_the_hint_once()
    {
        _ = Culture;
        await Settings.EnsureLoadedAsync();

        await Settings.UpdatePreferencesAsync(p => p with { Culture = "de" });
        await Settings.UpdatePreferencesAsync(p => p with { LargeText = true });
        await Settings.UpdatePreferencesAsync(p => p with { Culture = null });

        Assert.Equal(["de", null], _hint.Writes);
    }

    [Fact]
    public async Task A_hint_that_matches_the_loaded_choice_is_not_written_again()
    {
        _hint.Stored = "de";
        await Repository.SetAsync("app.preferences", """{"culture":"de","theme":"Dark","font":"Nunito"}""");
        _ = Culture;

        await Settings.EnsureLoadedAsync();

        Assert.Empty(_hint.Writes);
    }

    private sealed class FakeHint : IStartupCultureHint
    {
        public string? Stored { get; set; }

        public List<string?> Writes { get; } = [];

        public string? Read() => Stored;

        public void Write(string? culture)
        {
            Writes.Add(culture);
            Stored = culture;
        }
    }

    /// <summary>Keeps the database closed, so that the gate stays on the loading screen.</summary>
    private sealed class HeldOpener : IDatabaseOpener
    {
        private readonly TaskCompletionSource _open = new();

        public Task OpenAsync(CancellationToken cancellationToken = default) => _open.Task;
    }
}
