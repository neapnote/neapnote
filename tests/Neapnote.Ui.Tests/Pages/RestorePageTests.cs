using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Backup;
using Neapnote.Core.Entries;
using Neapnote.Core.Platform;
using Neapnote.Ui.Pages;
using Neapnote.Ui.Tests.Backup;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>The restore flow on /restore: file, passphrase, preview, then replace (two confirmations) or merge (one).</summary>
public class RestorePageTests : UiTestContext
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static readonly byte[] FileContent = [9, 8, 7, 6];
    private const string Passphrase = "correct horse battery";

    private readonly FakeBackupService _backup = new();
    private readonly FakeFileShare _files = new() { ToPick = ("2026-10-01.neapbak", FileContent) };
    private readonly RecordingHaptics _haptics = new();

    public RestorePageTests()
    {
        _backup.Target = EntryRepository;
        Services.AddSingleton<IBackupService>(_backup);
        Services.AddSingleton<IFileShareService>(_files);
        Services.AddSingleton<IHapticsService>(_haptics);
    }

    private BackupData Backup(bool withPicture = false)
    {
        var settings = new Dictionary<string, string>();
        if (withPicture)
        {
            settings[BackupFormat.WallpaperSettingKey] = "AAAA";
        }

        return new BackupData(new DateTimeOffset(2026, 10, 1, 8, 30, 0, TimeSpan.Zero),
        [
            Entry.Create(new DateOnly(2026, 9, 1), new NotePayload { Text = "a" }, Clock),
            Entry.Create(new DateOnly(2026, 9, 30), new NotePayload { Text = "b" }, Clock),
            Entry.Create(new DateOnly(2026, 9, 15), new CrashPayload { StartUtc = Clock.UtcNow.AddDays(-40), EndUtc = Clock.UtcNow.AddDays(-39) }, Clock),
        ], settings, [], []);
    }

    private async Task<IRenderedComponent<RestorePage>> RenderAsync(string? from = null)
    {
        await Settings.EnsureLoadedAsync();
        Services.GetRequiredService<NavigationManager>().NavigateTo(from is null ? "restore" : $"restore?from={from}");
        return Render<RestorePage>();
    }

    private static IElement Button(IRenderedComponent<RestorePage> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text);

    private async Task<IRenderedComponent<RestorePage>> OpenAsync(BackupData? data)
    {
        _backup.Opened = data;
        var cut = await RenderAsync();
        cut.Find(".restore-pick").Click();
        cut.WaitForAssertion(() => cut.Find("#restore-pass"), Timeout);
        cut.Find("#restore-pass").Input(Passphrase);
        cut.Find(".restore-open").Click();
        return cut;
    }

    private async Task<IRenderedComponent<RestorePage>> PreviewAsync()
    {
        var cut = await OpenAsync(Backup());
        cut.WaitForAssertion(() => cut.Find(".restore-preview"), Timeout);
        return cut;
    }

    [Fact]
    public async Task Without_file_dialogs_there_is_only_a_quiet_notice()
    {
        _files.Available = false;

        var cut = await RenderAsync();

        Assert.Empty(cut.FindAll(".restore-pick"));
        Assert.Contains("not available", cut.Find("[role=status]").TextContent);
    }

    [Fact]
    public async Task Cancelling_the_file_dialog_stays_on_the_first_step()
    {
        _files.ToPick = null;
        var cut = await RenderAsync();

        cut.Find(".restore-pick").Click();

        Assert.NotNull(cut.Find(".restore-pick"));
        Assert.Empty(cut.FindAll("#restore-pass"));
    }

    [Fact]
    public async Task A_slow_file_shows_a_waiting_state_until_it_has_arrived()
    {
        _files.PickGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cut = await RenderAsync();

        cut.Find(".restore-pick").Click();

        Assert.Contains("Loading the file", cut.Find(".backup-working[role=status]").TextContent);
        Assert.Empty(cut.FindAll(".restore-pick"));
        _files.PickGate.SetResult();
        cut.WaitForAssertion(() => cut.Find("#restore-pass"), Timeout);
        Assert.Empty(cut.FindAll(".backup-working"));
    }

    [Fact]
    public async Task Cancelling_a_slow_pick_returns_to_the_first_step()
    {
        _files.ToPick = null;
        _files.PickGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cut = await RenderAsync();
        cut.Find(".restore-pick").Click();
        Assert.NotNull(cut.Find(".backup-working"));

        _files.PickGate.SetResult();

        cut.WaitForAssertion(() => cut.Find(".restore-pick"), Timeout);
        Assert.Empty(cut.FindAll(".backup-working"));
    }

    [Fact]
    public async Task The_picked_file_and_the_passphrase_open_a_preview_with_counts_and_dates()
    {
        _backup.Opened = Backup(withPicture: true);
        var cut = await RenderAsync();
        cut.Find(".restore-pick").Click();
        cut.WaitForAssertion(() => Assert.Contains("2026-10-01.neapbak", cut.Find(".restore-file").TextContent), Timeout);
        Assert.True(cut.Find(".restore-open").HasAttribute("disabled"));

        cut.Find("#restore-pass").Input(Passphrase);
        cut.Find(".restore-open").Click();

        cut.WaitForAssertion(() => cut.Find(".restore-preview"), Timeout);
        Assert.Equal(FileContent, _backup.OpenedWith?.File);
        Assert.Equal(Passphrase, _backup.OpenedWith?.Passphrase);
        var facts = cut.FindAll(".restore-facts li").Select(li => li.TextContent).ToList();
        Assert.Contains(facts, f => f.StartsWith("Created: 10/1/2026", StringComparison.Ordinal));
        Assert.Contains("Period: 9/1/2026 to 9/30/2026", facts);
        Assert.Contains("Entries: 3", facts);
        Assert.Contains("Crashes: 1", facts);
        Assert.Contains("Background picture: included", facts);
        Assert.Null(_backup.Replaced);
    }

    [Fact]
    public async Task Clearing_the_passphrase_disables_opening_again()
    {
        var cut = await RenderAsync();
        cut.Find(".restore-pick").Click();
        cut.WaitForAssertion(() => cut.Find("#restore-pass"), Timeout);
        Assert.Empty(cut.FindAll(".passphrase-field__clear"));
        cut.Find("#restore-pass").Input(Passphrase);
        Assert.False(cut.Find(".restore-open").HasAttribute("disabled"));

        cut.Find(".passphrase-field__clear").Click();

        Assert.Equal("", cut.Find("#restore-pass").GetAttribute("value"));
        Assert.True(cut.Find(".restore-open").HasAttribute("disabled"));
        Assert.Empty(cut.FindAll(".passphrase-field__clear"));
    }

    [Fact]
    public async Task Second_choices_are_outlined_buttons_and_cancel_stays_the_primary_one()
    {
        var cut = await PreviewAsync();
        Assert.Contains("button--primary", cut.Find(".restore-replace").ClassName);
        Assert.Contains("button--secondary", Button(cut, "Choose another file").ClassName);

        cut.Find(".restore-replace").Click();
        Assert.Contains("button--primary", Button(cut, "Back").ClassName);
        Assert.Contains("button--secondary", cut.Find(".restore-continue").ClassName);

        cut.Find(".restore-continue").Click();
        Assert.Contains("button--primary", cut.Find(".restore-cancel").ClassName);
        Assert.Contains("button--secondary", cut.Find(".restore-confirm-replace").ClassName);
        Assert.Empty(cut.FindAll("main > section button.button--quiet, .backup-actions .button--quiet"));
    }

    [Theory]
    [InlineData(BackupFailure.WrongPassphraseOrDamaged, "passphrase is not right")]
    [InlineData(BackupFailure.NotABackup, "not a neapnote backup")]
    [InlineData(BackupFailure.UnsupportedVersion, "newer version")]
    [InlineData(BackupFailure.TooLarge, "too large")]
    [InlineData(BackupFailure.InvalidParameters, "not valid")]
    [InlineData(BackupFailure.InvalidContent, "not valid")]
    public async Task Every_failure_has_its_own_calm_text_and_says_nothing_changed(BackupFailure failure, string text)
    {
        _backup.OpenFailure = failure;

        var cut = await OpenAsync(null);

        cut.WaitForAssertion(() =>
        {
            var message = cut.Find(".restore-error").TextContent;
            Assert.Contains(text, message);
            Assert.Contains("Nothing was changed", message);
        }, Timeout);
        Assert.Null(_backup.Replaced);
    }

    [Fact]
    public async Task A_wrong_passphrase_can_be_tried_again_with_the_same_file()
    {
        var cut = await OpenAsync(null);
        cut.WaitForAssertion(() => cut.Find(".restore-retry"), Timeout);

        cut.Find(".restore-retry").Click();
        _backup.Opened = Backup();
        cut.Find(".restore-open").Click();

        cut.WaitForAssertion(() => cut.Find(".restore-preview"), Timeout);
        Assert.Equal(FileContent, _backup.OpenedWith?.File);
    }

    [Fact]
    public async Task Other_failures_offer_only_another_file()
    {
        _backup.OpenFailure = BackupFailure.NotABackup;

        var cut = await OpenAsync(null);

        cut.WaitForAssertion(() => cut.Find(".restore-pick-another"), Timeout);
        Assert.Empty(cut.FindAll(".restore-retry"));
    }

    [Fact]
    public async Task Replacing_needs_two_steps_and_cancel_is_the_highlighted_one()
    {
        var cut = await PreviewAsync();

        cut.Find(".restore-replace").Click();
        Assert.Contains("entries that can no longer be opened", cut.Find(".restore-confirm").TextContent);
        Assert.Contains("encrypted copy", cut.Find(".restore-confirm").TextContent);
        Assert.Contains("deletes it after seven days", cut.Find(".restore-confirm").TextContent);
        cut.Find(".restore-continue").Click();

        Assert.Contains("button--primary", cut.Find(".restore-cancel").ClassName);
        cut.Find(".restore-cancel").Click();

        Assert.NotNull(cut.Find(".restore-preview"));
        Assert.Null(_backup.Replaced);
    }

    [Fact]
    public async Task Confirming_replaces_the_data_and_goes_to_today()
    {
        var data = Backup();
        _backup.Opened = data;
        var cut = await OpenAsync(data);
        cut.WaitForAssertion(() => cut.Find(".restore-preview"), Timeout);

        cut.Find(".restore-replace").Click();
        cut.Find(".restore-continue").Click();
        cut.Find(".restore-confirm-replace").Click();

        // The restorer passes the data on with the device's consent applied, so compare the entries.
        cut.WaitForAssertion(() => Assert.Equal(data.Entries, _backup.Replaced?.Entries), Timeout);
        Assert.Equal(3, EntryRepository.Entries.Count);
        var navigation = Services.GetRequiredService<NavigationManager>();
        Assert.Equal("", navigation.ToBaseRelativePath(navigation.Uri));
        Assert.Equal([HapticKind.Confirm], _haptics.Kinds);
    }

    [Theory]
    [InlineData(BackupFailure.NotEnoughSpace, "not enough free storage")]
    [InlineData(BackupFailure.SafetyCopyFailed, "safety copy")]
    public async Task A_failed_replace_returns_to_the_preview_and_says_nothing_changed(BackupFailure failure, string text)
    {
        _backup.ReplaceFailure = new BackupException(failure);
        var cut = await PreviewAsync();

        cut.Find(".restore-replace").Click();
        cut.Find(".restore-continue").Click();
        cut.Find(".restore-confirm-replace").Click();

        cut.WaitForAssertion(() =>
        {
            var message = cut.Find(".restore-preview ~ .restore-error").TextContent;
            Assert.Contains(text, message);
            Assert.Contains("Nothing was changed", message);
        }, Timeout);
        Assert.Empty(_haptics.Kinds);
    }

    [Fact]
    public async Task An_unexpected_replace_failure_says_nothing_changed()
    {
        _backup.ReplaceFailure = new IOException();
        var cut = await PreviewAsync();

        cut.Find(".restore-replace").Click();
        cut.Find(".restore-continue").Click();
        cut.Find(".restore-confirm-replace").Click();

        cut.WaitForAssertion(() => Assert.Contains("Restoring did not work", cut.Find(".restore-error").TextContent), Timeout);
    }

    [Theory]
    [InlineData("onboarding", "onboarding")]
    [InlineData("settings", "settings/backup")]
    [InlineData(null, "settings/backup")]
    public async Task Back_leads_to_where_the_page_was_opened_from(string? from, string href)
    {
        var cut = await RenderAsync(from);

        Assert.Equal(href, cut.Find("a.button--quiet").GetAttribute("href"));
    }

    [Fact]
    public async Task Choosing_another_file_forgets_the_opened_backup()
    {
        var cut = await PreviewAsync();

        Button(cut, "Choose another file").Click();

        Assert.NotNull(cut.Find(".restore-pick"));
        Assert.Empty(cut.FindAll(".restore-preview"));
    }

    [Fact]
    public async Task The_first_onboarding_and_the_backup_settings_lead_here()
    {
        await Settings.EnsureLoadedAsync();

        var onboarding = Render<Onboarding>();
        onboarding.WaitForAssertion(() =>
            Assert.Equal("restore?from=onboarding", onboarding.Find(".onboarding__restore").GetAttribute("href")), Timeout);

        var backup = Render<BackupPage>();
        Assert.Equal("restore?from=settings", backup.Find(".backup-restore").GetAttribute("href"));
    }

    [Fact]
    public async Task A_repeated_onboarding_does_not_offer_the_restore()
    {
        await Settings.AcceptDisclaimerAsync();
        await Settings.CompleteOnboardingAsync(Settings.Current.Modules);

        var onboarding = Render<Onboarding>();

        onboarding.WaitForAssertion(() => onboarding.Find("h1"), Timeout);
        Assert.Empty(onboarding.FindAll(".onboarding__restore"));
    }

    private void StoreOnDevice(string text, DateOnly day)
    {
        var entry = Entry.Create(day, new NotePayload { Text = text }, Clock);
        EntryRepository.Entries[entry.Id] = entry;
    }

    [Fact]
    public async Task Merging_is_not_offered_on_a_device_without_entries()
    {
        var cut = await PreviewAsync();

        Assert.Empty(cut.FindAll(".restore-merge"));
        Assert.Single(cut.FindAll(".restore-replace"));
    }

    [Fact]
    public async Task Merging_is_offered_when_the_device_has_unreadable_entries_only()
    {
        _backup.Unreadable.Add(new StoredEntryKey(Guid.NewGuid(), new DateOnly(2026, 8, 1), Neapnote.Core.Modules.ModuleId.Energy));

        var cut = await PreviewAsync();

        Assert.Single(cut.FindAll(".restore-merge"));
    }

    [Fact]
    public async Task The_merge_summary_counts_new_and_left_out_entries_and_one_confirmation_merges()
    {
        StoreOnDevice("device", new DateOnly(2026, 9, 30));
        var cut = await PreviewAsync();

        cut.Find(".restore-merge").Click();
        var summary = cut.Find(".restore-merge-confirm").TextContent;
        Assert.Contains("New entries: 2", summary);
        Assert.Contains("Left out: 1", summary);
        Assert.Contains("Day already recorded here: 1", summary);
        Assert.Contains("Nothing on this device is changed or removed", summary);
        Assert.Contains("button--primary", cut.Find(".restore-merge-confirm .restore-cancel").ClassName);

        cut.Find(".restore-confirm-merge").Click();

        cut.WaitForAssertion(() => Assert.NotNull(_backup.Merged), Timeout);
        Assert.Equal(3, EntryRepository.Entries.Count);
        Assert.Null(_backup.Replaced);
        var navigation = Services.GetRequiredService<NavigationManager>();
        Assert.Equal("", navigation.ToBaseRelativePath(navigation.Uri));
        Assert.Equal([HapticKind.Confirm], _haptics.Kinds);
    }

    [Fact]
    public async Task Cancelling_the_merge_returns_to_the_preview_without_changes()
    {
        StoreOnDevice("device", new DateOnly(2026, 1, 1));
        var cut = await PreviewAsync();

        cut.Find(".restore-merge").Click();
        cut.Find(".restore-merge-confirm .restore-cancel").Click();

        cut.Find(".restore-preview");
        Assert.Null(_backup.Merged);
        Assert.Single(EntryRepository.Entries);
    }

    [Fact]
    public async Task A_failed_merge_returns_to_the_preview_and_says_nothing_changed()
    {
        StoreOnDevice("device", new DateOnly(2026, 1, 1));
        _backup.MergeFailure = new BackupException(BackupFailure.NotEnoughSpace);
        var cut = await PreviewAsync();

        cut.Find(".restore-merge").Click();
        cut.Find(".restore-confirm-merge").Click();

        cut.WaitForAssertion(() => Assert.Contains("Nothing was changed", cut.Find(".restore-error").TextContent), Timeout);
        Assert.Single(EntryRepository.Entries);
    }
}
