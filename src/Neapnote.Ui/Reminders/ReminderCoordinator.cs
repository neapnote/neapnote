using Microsoft.Extensions.Logging;
using Neapnote.Core.Platform;
using Neapnote.Core.Reminders;
using Neapnote.Core.Settings;

namespace Neapnote.Ui.Reminders;

/// <summary>
/// Keeps the planned reminder in line with <see cref="AppPreferences"/>, which stay authoritative.
/// It is the only caller of <see cref="INotificationService.ApplyReminderAsync"/>, so a language change or a future
/// restore follows without further code. As long as the settings are unreadable it leaves everything as it is.
/// A day that is already recorded (<see cref="AppPreferences.CompletedDaysShown"/>) gets no reminder: the next one is
/// planned for tomorrow.
/// </summary>
public sealed class ReminderCoordinator : IDisposable
{
    private readonly IAppSettingsService _settings;
    private readonly IClock _clock;
    private readonly INotificationService _notifications;
    private readonly ILogger<ReminderCoordinator> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private (ReminderConfig Config, DateOnly? NotBefore)? _applied;

    public ReminderCoordinator(
        IAppSettingsService settings, INotificationService notifications, IClock clock, ILogger<ReminderCoordinator> logger)
    {
        _settings = settings;
        _clock = clock;
        _notifications = notifications;
        _logger = logger;
        settings.Changed += OnSettingsChanged;
    }

    /// <summary>Applies the current settings if this process has not done so yet. Never throws.</summary>
    public async Task SyncAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (!_settings.IsLoaded || !_notifications.IsAvailable)
            {
                return;
            }

            // Read inside the gate: of two quick changes the later one wins.
            var preferences = _settings.Current.Preferences;
            var config = ReminderConfig.From(preferences);
            var today = _clock.Today();
            DateOnly? notBefore = config.Enabled && preferences.CompletedDaysShown?.Contains(today) == true
                ? today.AddDays(1)
                : null;
            if ((config, notBefore) != _applied)
            {
                await _notifications.ApplyReminderAsync(config, notBefore);
                _applied = (config, notBefore);
            }
        }
        catch (Exception ex)
        {
            ReminderLog.ApplyFailed(_logger, ex.GetType().Name);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        _gate.Dispose();
    }

    private void OnSettingsChanged() => _ = SyncAsync();
}
