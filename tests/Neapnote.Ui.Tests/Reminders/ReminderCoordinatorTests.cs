using Microsoft.Extensions.Logging;
using Neapnote.Core.Reminders;
using Neapnote.Core.Settings;
using Neapnote.Ui.Reminders;

namespace Neapnote.Ui.Tests.Reminders;

public class ReminderCoordinatorTests
{
    private static readonly DateOnly Today = new(2026, 10, 28);

    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 10, 28, 9, 0, 0, TimeSpan.Zero));
    private readonly InMemorySettingsRepository _repository = new();
    private readonly FakeNotifications _notifications = new();
    private readonly AppSettingsService _settings;
    private readonly ReminderCoordinator _coordinator;
    private readonly CapturingLoggerProvider _logs = new();

    public ReminderCoordinatorTests()
    {
        _settings = new AppSettingsService(_repository, _clock);
        _coordinator = new ReminderCoordinator(_settings, _notifications, _clock, new Logger<ReminderCoordinator>(new LoggerFactory([_logs])));
    }

    [Fact]
    public async Task Nothing_happens_before_the_settings_are_loaded()
    {
        await _coordinator.SyncAsync();

        Assert.Empty(_notifications.Applied);
    }

    [Fact]
    public async Task The_start_applies_the_stored_state_once()
    {
        await _settings.EnsureLoadedAsync();
        await _coordinator.SyncAsync();

        Assert.Equal([new ReminderConfig(false, new TimeOnly(19, 0), null)], _notifications.Applied);
    }

    [Fact]
    public async Task Turning_it_on_changing_the_time_and_the_language_apply_each_change()
    {
        await _settings.EnsureLoadedAsync();
        await _settings.UpdatePreferencesAsync(p => p with { ReminderEnabled = true });
        await _settings.UpdatePreferencesAsync(p => p with { ReminderTime = new TimeOnly(8, 15) });
        await _settings.UpdatePreferencesAsync(p => p with { Culture = "de" });
        await _coordinator.SyncAsync();

        Assert.Equal(new ReminderConfig(true, new TimeOnly(8, 15), "de"), _notifications.Applied[^1]);
        Assert.Equal(4, _notifications.Applied.Count);
    }

    [Fact]
    public async Task Other_settings_do_not_touch_the_alarm()
    {
        await _settings.EnsureLoadedAsync();
        await _coordinator.SyncAsync();
        var before = _notifications.Applied.Count;

        await _settings.UpdatePreferencesAsync(p => p with { LargeText = true });
        await _coordinator.SyncAsync();

        Assert.Equal(before, _notifications.Applied.Count);
    }

    [Fact]
    public async Task A_host_without_notifications_is_left_alone()
    {
        _notifications.IsAvailable = false;
        await _settings.EnsureLoadedAsync();
        await _coordinator.SyncAsync();

        Assert.Empty(_notifications.Applied);
    }

    [Fact]
    public async Task A_failure_is_logged_by_type_only_and_tried_again_later()
    {
        await _settings.EnsureLoadedAsync();
        await _coordinator.SyncAsync();
        _notifications.ApplyFails = new InvalidOperationException("sentinel 19:30 de");

        await _settings.UpdatePreferencesAsync(p => p with { ReminderEnabled = true, ReminderTime = new TimeOnly(19, 30), Culture = "de" });
        await _coordinator.SyncAsync();

        Assert.NotEmpty(_logs.Entries);
        Assert.All(_logs.Entries, entry =>
        {
            Assert.Null(entry.Exception);
            Assert.Contains("InvalidOperationException", entry.Message);
            Assert.DoesNotContain("sentinel", entry.Message);
            Assert.DoesNotContain("19", entry.Message);
        });

        _notifications.ApplyFails = null;
        await _coordinator.SyncAsync();
        Assert.True(_notifications.Applied[^1].Enabled);
    }

    [Fact]
    public async Task A_recorded_day_moves_the_next_reminder_to_tomorrow()
    {
        await _settings.EnsureLoadedAsync();
        await _settings.UpdatePreferencesAsync(p => p with { ReminderEnabled = true });
        await _coordinator.SyncAsync();
        Assert.Null(_notifications.AppliedNotBefore[^1]);

        await _settings.UpdatePreferencesAsync(p => p with { CompletedDaysShown = [Today] });
        await _coordinator.SyncAsync();

        Assert.Equal(Today.AddDays(1), _notifications.AppliedNotBefore[^1]);
        Assert.True(_notifications.Applied[^1].Enabled);
    }

    [Fact]
    public async Task A_day_that_is_not_recorded_or_an_earlier_one_changes_nothing()
    {
        await _settings.EnsureLoadedAsync();
        await _settings.UpdatePreferencesAsync(p => p with
        {
            ReminderEnabled = true,
            CompletedDaysShown = [Today.AddDays(-1), Today.AddDays(1)],
        });
        await _coordinator.SyncAsync();

        Assert.Null(_notifications.AppliedNotBefore[^1]);
    }

    [Fact]
    public async Task The_skip_is_found_again_at_the_next_start()
    {
        await _settings.EnsureLoadedAsync();
        await _settings.UpdatePreferencesAsync(p => p with { ReminderEnabled = true, CompletedDaysShown = [Today] });

        using var restarted = new ReminderCoordinator(_settings, _notifications, _clock,
            new Logger<ReminderCoordinator>(new LoggerFactory([_logs])));
        await restarted.SyncAsync();

        Assert.Equal(Today.AddDays(1), _notifications.AppliedNotBefore[^1]);
    }

    [Fact]
    public async Task Changing_the_time_on_a_recorded_day_keeps_the_skip()
    {
        await _settings.EnsureLoadedAsync();
        await _settings.UpdatePreferencesAsync(p => p with { ReminderEnabled = true, CompletedDaysShown = [Today] });
        await _coordinator.SyncAsync();

        await _settings.UpdatePreferencesAsync(p => p with { ReminderTime = new TimeOnly(21, 30) });
        await _coordinator.SyncAsync();

        Assert.Equal(new TimeOnly(21, 30), _notifications.Applied[^1].Time);
        Assert.Equal(Today.AddDays(1), _notifications.AppliedNotBefore[^1]);
    }

    [Fact]
    public async Task Recording_the_day_does_not_plan_twice_when_nothing_else_changed()
    {
        await _settings.EnsureLoadedAsync();
        await _settings.UpdatePreferencesAsync(p => p with { ReminderEnabled = true, CompletedDaysShown = [Today] });
        await _coordinator.SyncAsync();
        var calls = _notifications.Applied.Count;

        await _settings.UpdatePreferencesAsync(p => p with { LargeText = true });
        await _coordinator.SyncAsync();

        Assert.Equal(calls, _notifications.Applied.Count);
    }

    [Fact]
    public async Task A_switched_off_reminder_ignores_the_recorded_day()
    {
        await _settings.EnsureLoadedAsync();
        await _settings.UpdatePreferencesAsync(p => p with { CompletedDaysShown = [Today] });
        await _coordinator.SyncAsync();

        Assert.Null(_notifications.AppliedNotBefore[^1]);
    }
}
