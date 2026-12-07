using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Backup;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;
using Neapnote.Ui.Pages;
using Neapnote.Ui.Tests.Backup;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>The export flow on settings/backup: passphrase, warning, waiting, result, save and share.</summary>
public class BackupPageTests : UiTestContext
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private const string OwnPassphrase = "correct horse battery";

    private readonly FakeBackupService _backup = new();
    private readonly FakeFileShare _files = new();
    private readonly FakeClipboard _clipboard = new();
    private readonly RecordingHaptics _haptics = new();

    public BackupPageTests()
    {
        Services.AddSingleton<IBackupService>(_backup);
        Services.AddSingleton<IFileShareService>(_files);
        Services.AddSingleton<IClipboardService>(_clipboard);
        Services.AddSingleton<IHapticsService>(_haptics);
    }

    private async Task<IRenderedComponent<BackupPage>> StartAsync()
    {
        await Settings.EnsureLoadedAsync();
        var cut = Render<BackupPage>();
        cut.Find(".backup-start").Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".backup-create")), Timeout);
        return cut;
    }

    [Theory]
    [InlineData("en", "You are responsible for your own backups.")]
    [InlineData("de", "Für deine Backups bist du selbst verantwortlich.")]
    [InlineData("es", "La responsabilidad de tus copias de seguridad es tuya.")]
    [InlineData("bs", "Odgovornost za backupe je na tebi.")]
    public async Task The_page_says_who_is_responsible_for_backups(string culture, string sentence)
    {
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Culture = culture });

        var cut = Render<BackupPage>();

        Assert.Equal(sentence, cut.Find(".backup-responsibility").TextContent);
    }

    private static IElement Button(IRenderedComponent<BackupPage> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text);

    private static void Confirm(IRenderedComponent<BackupPage> cut) =>
        cut.Find(".backup-warning input[type=checkbox]").Change(true);

    private static bool CreateDisabled(IRenderedComponent<BackupPage> cut) => cut.Find(".backup-create").HasAttribute("disabled");

    private static void TypeOwn(IRenderedComponent<BackupPage> cut, string first, string second)
    {
        Button(cut, "Your own").Click();
        cut.Find("#backup-pass").Input(first);
        cut.Find("#backup-pass-repeat").Input(second);
    }

    [Fact]
    public async Task Without_file_dialogs_there_is_a_quiet_notice_instead_of_the_button()
    {
        _files.Available = false;
        await Settings.EnsureLoadedAsync();

        var cut = Render<BackupPage>();

        Assert.Empty(cut.FindAll(".backup-start"));
        Assert.Contains("not available", cut.Markup);
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, "It holds single measurements from Health Connect from 2/3/2026; for earlier days only the day values.")]
    [InlineData(true, "From Health Connect it holds only the day values.")]
    public async Task A_trimmed_backup_says_from_when_it_holds_single_measurements(bool trimmed, string? expected)
    {
        DateOnly? from = expected?.Contains("2/3/2026") == true ? new DateOnly(2026, 2, 3) : null;
        _backup.ExportResult = new BackupExportResult([1, 2, 3], 3, 0, 400, trimmed, from);
        var cut = await StartAsync();

        Confirm(cut);
        cut.Find(".backup-create").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".backup-result")), Timeout);
        Assert.Equal(expected, cut.FindAll(".backup-raw-cut").SingleOrDefault()?.TextContent.Trim());
    }

    [Fact]
    public async Task The_suggestion_needs_only_the_checkbox_and_is_what_gets_exported()
    {
        var cut = await StartAsync();
        var words = cut.Find(".backup-suggestion__words").TextContent;
        Assert.Equal(PassphraseGenerator.WordCount, words.Split('-').Length);
        Assert.True(CreateDisabled(cut));

        Confirm(cut);
        Assert.False(CreateDisabled(cut));
        cut.Find(".backup-create").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".backup-result")), Timeout);
        Assert.Equal(words, _backup.Passphrase);
        Assert.False(_backup.IncludeWallpaper);
        Assert.Contains("Entries in the backup: 3", cut.Markup);
        Assert.Empty(cut.FindAll(".backup-incomplete"));
    }

    [Fact]
    public async Task Other_words_change_the_suggestion_and_ask_for_the_checkbox_again()
    {
        var cut = await StartAsync();
        Confirm(cut);
        var before = cut.Find(".backup-suggestion__words").TextContent;

        // Six of 1024 words: a repeat is practically impossible, but the checkbox must clear in any case.
        Button(cut, "Other words").Click();

        Assert.True(CreateDisabled(cut));
        Assert.False(cut.Find(".backup-warning input[type=checkbox]").HasAttribute("checked"));
        Assert.NotEqual(before, cut.Find(".backup-suggestion__words").TextContent);
    }

    [Fact]
    public async Task An_own_passphrase_must_be_long_enough_and_typed_twice()
    {
        var cut = await StartAsync();
        Confirm(cut);

        TypeOwn(cut, "short", "short");
        Assert.True(CreateDisabled(cut));
        Assert.Contains("too short", cut.Find(".backup-strength__text").TextContent);

        TypeOwn(cut, OwnPassphrase, OwnPassphrase + "x");
        Assert.NotNull(cut.Find(".field-error[role=alert]"));
        Assert.True(CreateDisabled(cut));

        cut.Find("#backup-pass-repeat").Input(OwnPassphrase);
        Assert.Empty(cut.FindAll(".field-error[role=alert]"));
        Confirm(cut);
        cut.Find(".backup-create").Click();

        cut.WaitForAssertion(() => Assert.Equal(OwnPassphrase, _backup.Passphrase), Timeout);
    }

    [Fact]
    public async Task Clearing_an_own_passphrase_empties_only_that_field_and_clears_the_checkbox()
    {
        var cut = await StartAsync();
        TypeOwn(cut, OwnPassphrase, OwnPassphrase);
        Confirm(cut);
        Assert.Equal(2, cut.FindAll(".passphrase-field__clear").Count);

        cut.Find("#backup-pass + .passphrase-field__clear").Click();

        Assert.Equal("", cut.Find("#backup-pass").GetAttribute("value"));
        Assert.Equal(OwnPassphrase, cut.Find("#backup-pass-repeat").GetAttribute("value"));
        Assert.Single(cut.FindAll(".passphrase-field__clear"));
        Assert.False(cut.Find(".backup-warning input[type=checkbox]").HasAttribute("checked"));
        Assert.True(CreateDisabled(cut));
    }

    [Fact]
    public async Task Changing_the_kind_of_passphrase_clears_the_checkbox()
    {
        var cut = await StartAsync();
        Confirm(cut);

        Button(cut, "Your own").Click();

        Assert.False(cut.Find(".backup-warning input[type=checkbox]").HasAttribute("checked"));
    }

    [Fact]
    public async Task The_own_passphrase_is_hidden_until_shown()
    {
        var cut = await StartAsync();
        Button(cut, "Your own").Click();
        Assert.Equal("password", cut.Find("#backup-pass").GetAttribute("type"));

        Button(cut, "Show").Click();

        Assert.Equal("text", cut.Find("#backup-pass").GetAttribute("type"));
        Assert.Equal("text", cut.Find("#backup-pass-repeat").GetAttribute("type"));
    }

    [Fact]
    public async Task Copy_appears_only_with_a_clipboard_and_copies_the_suggestion_on_tap()
    {
        _clipboard.Supported = false;
        var hidden = await StartAsync();
        Assert.Empty(hidden.FindAll(".backup-copy"));
        Assert.Null(_clipboard.Copied);

        _clipboard.Supported = true;
        var cut = await StartAsync();
        Assert.Null(_clipboard.Copied);
        Assert.Contains("after one minute", cut.Find(".backup-suggestion .backup-note").TextContent);

        cut.Find(".backup-copy").Click();

        cut.WaitForAssertion(() => Assert.StartsWith("Copied.", cut.Find(".backup-suggestion .backup-note").TextContent), Timeout);
        Assert.Equal(cut.Find(".backup-suggestion__words").TextContent, _clipboard.Copied);
    }

    [Fact]
    public async Task Skipped_records_are_reported_as_an_incomplete_backup()
    {
        _backup.Skipped = 2;
        var cut = await StartAsync();
        Confirm(cut);

        cut.Find(".backup-create").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".backup-incomplete")), Timeout);
        Assert.Contains("incomplete", cut.Find(".backup-incomplete").TextContent);
        Assert.EndsWith("2", cut.Find(".backup-incomplete").TextContent.Trim());
        Assert.DoesNotContain("complete backup", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_backup_that_is_too_large_has_its_own_message_and_can_be_tried_again()
    {
        _backup.Failure = new BackupException(BackupFailure.TooLarge);
        var cut = await StartAsync();
        Confirm(cut);

        cut.Find(".backup-create").Click();

        cut.WaitForAssertion(() => Assert.Contains("too much data", cut.Find(".backup-error").TextContent), Timeout);
        cut.Find(".backup-retry").Click();
        Assert.NotNull(cut.Find(".backup-create"));
    }

    [Fact]
    public async Task Any_other_failure_says_that_nothing_changed()
    {
        _backup.Failure = new InvalidOperationException();
        var cut = await StartAsync();
        Confirm(cut);

        cut.Find(".backup-create").Click();

        cut.WaitForAssertion(() => Assert.Contains("Nothing was changed", cut.Find(".backup-error").TextContent), Timeout);
    }

    [Fact]
    public async Task Save_hands_the_file_with_a_backup_name_and_confirms()
    {
        var cut = await StartAsync();
        Confirm(cut);
        cut.Find(".backup-create").Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".backup-save")), Timeout);

        cut.Find(".backup-save").Click();

        cut.WaitForAssertion(() => Assert.Contains("Saved.", cut.Find(".backup-result").TextContent), Timeout);
        Assert.Equal("neapnote-2026-10-28.neapbak", _files.SavedName);
        Assert.True(ShareGuard.IsAllowed(_files.SavedName));
        Assert.Equal(FakeBackupService.File, _files.SavedContent);
    }

    [Fact]
    public async Task A_cancelled_save_shows_nothing_and_a_failed_one_keeps_the_backup()
    {
        var cut = await StartAsync();
        Confirm(cut);
        cut.Find(".backup-create").Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".backup-save")), Timeout);

        _files.SaveResult = false;
        cut.Find(".backup-save").Click();
        cut.WaitForAssertion(() => Assert.False(cut.Find(".backup-save").HasAttribute("disabled")), Timeout);
        Assert.DoesNotContain("Saved.", cut.Markup);

        _files.Throw = true;
        cut.Find(".backup-share").Click();
        cut.WaitForAssertion(() => Assert.Contains("Sharing did not work", cut.Find(".backup-result [role=alert]").TextContent), Timeout);
        Assert.NotNull(cut.Find(".backup-save"));
    }

    [Fact]
    public async Task Share_offers_the_same_file()
    {
        var cut = await StartAsync();
        Confirm(cut);
        cut.Find(".backup-create").Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".backup-share")), Timeout);

        cut.Find(".backup-share").Click();

        cut.WaitForAssertion(() => Assert.Equal("neapnote-2026-10-28.neapbak", _files.SharedName), Timeout);
    }

    [Fact]
    public async Task Done_returns_to_the_start_and_drops_the_file()
    {
        var cut = await StartAsync();
        Confirm(cut);
        cut.Find(".backup-create").Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".backup-done")), Timeout);

        cut.Find(".backup-done").Click();

        Assert.NotNull(cut.Find(".backup-start"));
        Assert.All(_backup.LastFile!, b => Assert.Equal(0, b));
    }

    [Fact]
    public async Task The_picture_option_appears_only_with_a_picture_and_is_off_by_default()
    {
        var without = await StartAsync();
        Assert.Empty(without.FindAll(".backup-wallpaper"));

        var jpeg = new byte[3000];
        jpeg[0] = 0xFF;
        jpeg[1] = 0xD8;
        jpeg[2] = 0xFF;
        await Services.GetRequiredService<WallpaperImageStore>().SetAsync(jpeg);
        var cut = await StartAsync();
        var option = cut.Find(".backup-wallpaper input");
        Assert.False(option.HasAttribute("checked"));
        Assert.Contains("3 KB", cut.Find(".backup-wallpaper").TextContent);

        option.Change(true);
        Confirm(cut);
        cut.Find(".backup-create").Click();

        cut.WaitForAssertion(() => Assert.True(_backup.IncludeWallpaper), Timeout);
    }

    [Fact]
    public async Task A_finished_backup_and_a_successful_save_confirm_by_haptics()
    {
        var cut = await StartAsync();
        Confirm(cut);
        cut.Find(".backup-create").Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".backup-save")), Timeout);
        Assert.Equal([HapticKind.Confirm], _haptics.Kinds);

        _files.SaveResult = false;
        cut.Find(".backup-save").Click();
        cut.WaitForAssertion(() => Assert.False(cut.Find(".backup-save").HasAttribute("disabled")), Timeout);
        Assert.Single(_haptics.Kinds);

        _files.SaveResult = true;
        cut.Find(".backup-save").Click();
        cut.WaitForAssertion(() => Assert.Equal([HapticKind.Confirm, HapticKind.Confirm], _haptics.Kinds), Timeout);
    }

    [Fact]
    public async Task Without_haptics_switched_on_nothing_vibrates()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { HapticsEnabled = false });
        var cut = await StartAsync();
        Confirm(cut);

        cut.Find(".backup-create").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".backup-save")), Timeout);
        Assert.Empty(_haptics.Kinds);
    }
}
