using Neapnote.Core.Platform;
using Neapnote.Core.Reminders;

namespace Neapnote.DevHost.Platform;

/// <summary>Grants the permission once asked and only remembers the reminder; a browser shows no notification.</summary>
internal sealed class FakeNotificationService : INotificationService
{
    private bool _granted;

    public bool IsAvailable => true;

    public event Action? PermissionMayHaveChanged;

    public Task<bool> IsPermissionGrantedAsync(CancellationToken cancellationToken = default) => Task.FromResult(_granted);

    public Task<bool> RequestPermissionAsync(CancellationToken cancellationToken = default)
    {
        _granted = true;
        PermissionMayHaveChanged?.Invoke();
        return Task.FromResult(true);
    }

    public Task OpenSystemSettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task ApplyReminderAsync(ReminderConfig config, DateOnly? notBeforeDay = null, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
