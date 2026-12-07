using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Backup;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Platform;
using Neapnote.Ui.Backup;
using Neapnote.Ui.Components;
using Neapnote.Ui.Crash;
using Neapnote.Ui.History;

namespace Neapnote.Ui.Tests.Backup;

/// <summary>Restoring in the running app: no stale autosave, no old session state.</summary>
public class RestoreCoordinatorTests : UiTestContext
{
    private static readonly DateOnly Day = new(2026, 10, 28);

    private readonly FakeBackupService _backup = new();
    private readonly RecordingHaptics _haptics = new();

    public RestoreCoordinatorTests()
    {
        _backup.Target = EntryRepository;
        Services.AddSingleton<IBackupService>(_backup);
        Services.AddSingleton<IHapticsService>(_haptics);
    }

    private BackupData Backup(params Entry[] entries) =>
        new(Clock.UtcNow, entries, new Dictionary<string, string>(), [], []);

    private RestoreCoordinator Coordinator => Services.GetRequiredService<RestoreCoordinator>();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task After_a_restore_one_sync_run_computes_the_restored_values(bool merge)
    {
        await EnableHealthConnectAsync();
        await Settings.EnsureLoadedAsync();
        var sync = Services.GetRequiredService<Neapnote.Ui.Health.HealthSyncCoordinator>();
        var completed = new TaskCompletionSource();
        sync.Completed += () => completed.TrySetResult();

        if (merge)
        {
            await Coordinator.MergeAsync(Backup());
        }
        else
        {
            await Coordinator.ReplaceAsync(Backup());
        }

        await completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failing_step_afterwards_still_reports_the_restore_and_goes_to_today(bool merge)
    {
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { HapticsEnabled = true });
        _haptics.FailWith = new InvalidOperationException();
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("restore");
        var data = Backup(Entry.Create(Day, new NotePayload { Text = "from the file" }, Clock));

        if (merge)
        {
            Assert.NotNull(await Coordinator.MergeAsync(data));
        }
        else
        {
            Assert.NotNull(await Coordinator.ReplaceAsync(data));
        }

        Assert.Equal(navigation.BaseUri, navigation.Uri);
        Assert.Single(EntryRepository.Entries.Values);
    }

    [Fact]
    public async Task A_waiting_autosave_does_not_overwrite_the_restored_data()
    {
        await Settings.EnsureLoadedAsync();
        var fromFile = Entry.Create(Day, new NotePayload { Text = "from the file" }, Clock);
        var entries = Services.GetRequiredService<ModuleEntryService>();
        var session = new AutosaveSession((payload, token) => entries.SaveAsync(Day, payload, token), TimeSpan.FromMilliseconds(20));
        using var _ = Services.GetRequiredService<PendingSaves>().Track(session);
        session.Queue(new NotePayload { Text = "typed before" });

        await Coordinator.ReplaceAsync(Backup(fromFile));
        await Task.Delay(150);
        await session.DisposeAsync();

        var note = Assert.Single(EntryRepository.Entries.Values);
        Assert.Equal("from the file", Assert.IsType<NotePayload>(note.Payload).Text);
    }

    [Fact]
    public async Task The_crash_state_shows_the_file_and_the_editor_is_closed()
    {
        await Settings.EnsureLoadedAsync();
        var onDevice = Entry.Create(Day, new CrashPayload { StartUtc = Clock.UtcNow.AddHours(-3) }, Clock);
        EntryRepository.Entries[onDevice.Id] = onDevice;
        var crash = Services.GetRequiredService<CrashState>();
        await crash.RefreshAsync();
        crash.OpenEditor(onDevice.Id, Day);
        Assert.NotNull(crash.Running);

        var fromFile = Entry.Create(Day, new CrashPayload { StartUtc = Clock.UtcNow.AddHours(-1) }, Clock);
        await Coordinator.ReplaceAsync(Backup(fromFile));

        Assert.Equal(fromFile.Id, crash.Running?.Id);
        Assert.Null(crash.Editor);
        Assert.Null(crash.JustEnded);
    }

    [Fact]
    public async Task Session_choices_are_forgotten_and_today_is_shown_with_a_notice_once()
    {
        await Settings.EnsureLoadedAsync();
        var history = Services.GetRequiredService<HistorySession>();
        history.Month = new DateOnly(2026, 1, 1);
        history.Symptom = "headache";
        var pickers = Services.GetRequiredService<TagPickerSession>();
        pickers.SetExpanded("note.tags", true);
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("restore");

        var result = await Coordinator.ReplaceAsync(Backup(Entry.Create(Day, new NotePayload { Text = "x" }, Clock)));

        Assert.Null(history.Month);
        Assert.Null(history.Symptom);
        Assert.False(pickers.IsExpanded("note.tags"));
        Assert.Equal("", navigation.ToBaseRelativePath(navigation.Uri));
        Assert.Equal([HapticKind.Confirm], _haptics.Kinds);
        var notice = Services.GetRequiredService<RestoreNotice>();
        Assert.Equal(new RestoreOutcome(Merged: false, result.EntriesWritten), notice.Take());
        Assert.Null(notice.Take());
    }

    [Fact]
    public async Task A_failed_replace_keeps_the_page_and_reports_the_failure()
    {
        await Settings.EnsureLoadedAsync();
        _backup.ReplaceFailure = new BackupException(BackupFailure.NotEnoughSpace);
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("restore");

        var failure = await Assert.ThrowsAsync<BackupException>(() => Coordinator.ReplaceAsync(Backup()));

        Assert.Equal(BackupFailure.NotEnoughSpace, failure.Failure);
        Assert.Equal("restore", navigation.ToBaseRelativePath(navigation.Uri));
        Assert.Empty(_haptics.Kinds);
        Assert.Null(Services.GetRequiredService<RestoreNotice>().Take());
    }

    [Fact]
    public async Task Merging_saves_a_waiting_autosave_and_keeps_it_next_to_the_file()
    {
        await Settings.EnsureLoadedAsync();
        var fromFile = Entry.Create(Day.AddDays(-1), new NotePayload { Text = "from the file" }, Clock);
        var entries = Services.GetRequiredService<ModuleEntryService>();
        var session = new AutosaveSession((payload, token) => entries.SaveAsync(Day, payload, token), TimeSpan.FromSeconds(30));
        using var _ = Services.GetRequiredService<PendingSaves>().Track(session);
        session.Queue(new NotePayload { Text = "typed before" });

        var summary = await Coordinator.MergeAsync(Backup(fromFile));
        await session.DisposeAsync();

        Assert.Equal(1, summary.Added);
        Assert.Equal(["from the file", "typed before"],
            EntryRepository.Entries.Values.Select(e => Assert.IsType<NotePayload>(e.Payload).Text).Order());
    }

    [Fact]
    public async Task Merging_keeps_the_device_entry_of_a_day_and_shows_today_with_a_merge_notice()
    {
        await Settings.EnsureLoadedAsync();
        var onDevice = Entry.Create(Day, new NotePayload { Text = "device" }, Clock);
        EntryRepository.Entries[onDevice.Id] = onDevice;
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("restore");

        await Coordinator.MergeAsync(Backup(Entry.Create(Day, new NotePayload { Text = "file" }, Clock)));

        Assert.Equal("device", Assert.IsType<NotePayload>(Assert.Single(EntryRepository.Entries.Values).Payload).Text);
        Assert.Equal("", navigation.ToBaseRelativePath(navigation.Uri));
        Assert.Equal([HapticKind.Confirm], _haptics.Kinds);
        Assert.Equal(new RestoreOutcome(Merged: true, Entries: 0, Skipped: 1), Services.GetRequiredService<RestoreNotice>().Take());
    }

    [Fact]
    public async Task A_failed_merge_keeps_the_page()
    {
        await Settings.EnsureLoadedAsync();
        _backup.MergeFailure = new BackupException(BackupFailure.SafetyCopyFailed);
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("restore");

        await Assert.ThrowsAsync<BackupException>(() => Coordinator.MergeAsync(Backup()));

        Assert.Equal("restore", navigation.ToBaseRelativePath(navigation.Uri));
        Assert.Empty(_haptics.Kinds);
        Assert.Null(Services.GetRequiredService<RestoreNotice>().Take());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task The_screen_stays_on_while_restoring_and_is_released_afterwards(bool merge, bool fail)
    {
        await Settings.EnsureLoadedAsync();
        var activeWhileRestoring = -1;
        _backup.WhileRestoring = () => activeWhileRestoring = ScreenAwake.Active;
        if (fail)
        {
            _backup.ReplaceFailure = new BackupException(BackupFailure.SafetyCopyFailed);
            _backup.MergeFailure = new BackupException(BackupFailure.SafetyCopyFailed);
        }

        var restore = merge ? (Task)Coordinator.MergeAsync(Backup()) : Coordinator.ReplaceAsync(Backup());
        if (fail)
        {
            await Assert.ThrowsAsync<BackupException>(() => restore);
        }
        else
        {
            await restore;
        }

        Assert.Equal(1, activeWhileRestoring);
        Assert.Equal(0, ScreenAwake.Active);
    }

    [Fact]
    public async Task A_waiting_autosave_is_saved_before_the_safety_copy_and_later_input_is_ignored()
    {
        await Settings.EnsureLoadedAsync();
        var fromFile = Entry.Create(Day, new NotePayload { Text = "from the file" }, Clock);
        var entries = Services.GetRequiredService<ModuleEntryService>();
        var session = new AutosaveSession((payload, token) => entries.SaveAsync(Day, payload, token), TimeSpan.FromSeconds(30));
        using var _ = Services.GetRequiredService<PendingSaves>().Track(session);
        session.Queue(new NotePayload { Text = "typed before" });
        // The real replace makes the safety copy first: what is stored at this moment is what the copy holds.
        List<string?>? storedWhenCopying = null;
        _backup.WhileRestoring = () => storedWhenCopying =
            [.. EntryRepository.Entries.Values.Select(e => (e.Payload as NotePayload)?.Text)];

        await Coordinator.ReplaceAsync(Backup(fromFile));
        session.Queue(new NotePayload { Text = "typed after" });
        await session.FlushAsync();

        Assert.Equal(["typed before"], storedWhenCopying);
        var note = Assert.Single(EntryRepository.Entries.Values);
        Assert.Equal("from the file", Assert.IsType<NotePayload>(note.Payload).Text);
    }

    [Fact]
    public async Task A_failed_save_before_replacing_is_logged_by_type_and_the_restore_goes_on()
    {
        var logs = new CapturingLoggerProvider();
        Services.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider>(logs);
        await Settings.EnsureLoadedAsync();
        var session = new AutosaveSession((_, _) => throw new IOException(), TimeSpan.FromSeconds(30));
        using var _ = Services.GetRequiredService<PendingSaves>().Track(session);
        session.Queue(new NotePayload { Text = "typed before" });
        var fromFile = Entry.Create(Day, new NotePayload { Text = "from the file" }, Clock);

        await Coordinator.ReplaceAsync(Backup(fromFile));

        Assert.Equal("from the file",
            Assert.IsType<NotePayload>(Assert.Single(EntryRepository.Entries.Values).Payload).Text);
        var entry = Assert.Single(logs.Entries, e => e.Message.StartsWith("Saving a waiting change", StringComparison.Ordinal));
        Assert.Contains(nameof(IOException), entry.Values);
        Assert.DoesNotContain(logs.Entries, e => e.Message.Contains("typed before", StringComparison.Ordinal));
    }
}
