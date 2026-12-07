using Neapnote.Core.Reminders;

namespace Neapnote.Core.Platform;

/// <summary>
/// Local notifications only; there is no push channel.
/// </summary>
public interface INotificationService
{
    /// <summary>Whether this host can show notifications at all. Without it the Ui leaves the setting out.</summary>
    bool IsAvailable { get; }

    /// <summary>The person may have changed the permission outside the app, e.g. in the system settings.</summary>
    event Action? PermissionMayHaveChanged;

    /// <summary>Whether a notification would be shown right now.</summary>
    Task<bool> IsPermissionGrantedAsync(CancellationToken cancellationToken = default);

    /// <summary>Asks for the notification permission. Returns whether it is granted.</summary>
    Task<bool> RequestPermissionAsync(CancellationToken cancellationToken = default);

    /// <summary>Opens the system's notification settings of this app.</summary>
    Task OpenSystemSettingsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes the daily reminder match <paramref name="config"/>, replacing whatever was planned. Safe to repeat.
    /// <paramref name="notBeforeDay"/> skips the reminders of earlier local days (the day is already recorded). It is
    /// not stored: a restart of the device plans without it, because the background part knows nothing about entries.
    /// Pass it only when today is recorded: a reminder already shown is then withdrawn, as it is when the reminder is off.
    /// </summary>
    Task ApplyReminderAsync(ReminderConfig config, DateOnly? notBeforeDay = null, CancellationToken cancellationToken = default);
}

/// <summary>Default for hosts without notifications.</summary>
public sealed class NoNotificationService : INotificationService
{
    public bool IsAvailable => false;

    public event Action? PermissionMayHaveChanged
    {
        add { }
        remove { }
    }

    public Task<bool> IsPermissionGrantedAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);

    public Task<bool> RequestPermissionAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);

    public Task OpenSystemSettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task ApplyReminderAsync(ReminderConfig config, DateOnly? notBeforeDay = null, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
