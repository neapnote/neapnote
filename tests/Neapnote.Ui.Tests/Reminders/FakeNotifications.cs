using Neapnote.Core.Platform;
using Neapnote.Core.Reminders;

namespace Neapnote.Ui.Tests.Reminders;

internal sealed class FakeNotifications : INotificationService
{
    public bool IsAvailable { get; set; } = true;

    public bool Granted { get; set; }

    public bool GrantOnRequest { get; set; }

    public int Requests { get; private set; }

    public int SettingsOpened { get; private set; }

    public Exception? ApplyFails { get; set; }

    public List<ReminderConfig> Applied { get; } = [];

    /// <summary>The <c>notBeforeDay</c> of each call in <see cref="Applied"/>.</summary>
    public List<DateOnly?> AppliedNotBefore { get; } = [];

    public event Action? PermissionMayHaveChanged;

    public void RaisePermissionChanged() => PermissionMayHaveChanged?.Invoke();

    public Task<bool> IsPermissionGrantedAsync(CancellationToken cancellationToken = default) => Task.FromResult(Granted);

    public Task<bool> RequestPermissionAsync(CancellationToken cancellationToken = default)
    {
        Requests++;
        Granted = GrantOnRequest;
        return Task.FromResult(Granted);
    }

    public Task OpenSystemSettingsAsync(CancellationToken cancellationToken = default)
    {
        SettingsOpened++;
        return Task.CompletedTask;
    }

    public Task ApplyReminderAsync(ReminderConfig config, DateOnly? notBeforeDay = null, CancellationToken cancellationToken = default)
    {
        if (ApplyFails is { } failure)
        {
            throw failure;
        }

        Applied.Add(config);
        AppliedNotBefore.Add(notBeforeDay);
        return Task.CompletedTask;
    }
}
