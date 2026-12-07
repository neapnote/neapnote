using Android.Content;
using Android.OS;
using Neapnote.Core.Platform;
using Application = Android.App.Application;

namespace Neapnote.App;

/// <summary>
/// Copies the suggested passphrase (or, plainly, a project address) on an explicit tap. The clip is marked sensitive, so the
/// system shows no preview, and it is cleared after <see cref="IClipboardService.SensitiveClearAfter"/>, but only
/// while it is still this clip (same label and the timestamp the system gave it). The text itself is not kept.
/// Android lets only the app in the foreground read the clipboard; if the time runs out in the background, the
/// check happens when the app comes back.
/// </summary>
internal sealed class AndroidClipboardService : IClipboardService
{
    private const string Label = "neapnote-passphrase";

    private const string AddressLabel = "neapnote-address";

    // ClipDescription.EXTRA_IS_SENSITIVE (API 33); older systems honor the same extra name.
    private const string ExtraIsSensitive = "android.content.extra.IS_SENSITIVE";

    private long? _ourTimestamp;
    private DateTimeOffset _clearAt;
    private int _generation;

    public bool IsSupported => true;

    public Task<bool> CopySensitiveAsync(string text, CancellationToken cancellationToken = default) =>
        MainThread.InvokeOnMainThreadAsync(() =>
        {
            if (Manager is not { } manager)
            {
                return false;
            }

            var clip = ClipData.NewPlainText(Label, text)!;
            var extras = new PersistableBundle();
            extras.PutBoolean(ExtraIsSensitive, true);
            clip.Description!.Extras = extras;
            manager.PrimaryClip = clip;

            _ourTimestamp = manager.PrimaryClipDescription?.Timestamp;
            _clearAt = DateTimeOffset.UtcNow + IClipboardService.SensitiveClearAfter;
            var generation = ++_generation;
            _ = ClearLaterAsync(generation);
            return true;
        });

    /// <summary>A project address: no sensitive flag and no clearing, it may stay on the clipboard.</summary>
    public Task<bool> CopyAsync(string text, CancellationToken cancellationToken = default) =>
        MainThread.InvokeOnMainThreadAsync(() =>
        {
            if (Manager is not { } manager)
            {
                return false;
            }

            manager.PrimaryClip = ClipData.NewPlainText(AddressLabel, text)!;
            return true;
        });

    /// <summary>Called when the app comes to the foreground: catches up on a clearing that was due in the background.</summary>
    public void OnResumed()
    {
        if (_ourTimestamp is not null && DateTimeOffset.UtcNow >= _clearAt)
        {
            MainThread.BeginInvokeOnMainThread(() => TryClear());
        }
    }

    private static ClipboardManager? Manager =>
        Application.Context.GetSystemService(Context.ClipboardService) as ClipboardManager;

    private async Task ClearLaterAsync(int generation)
    {
        await Task.Delay(IClipboardService.SensitiveClearAfter);

        // Without window focus (app in the background, notification shade open) the clipboard cannot be read; try
        // again shortly while the app runs, and OnResumed catches the rest.
        while (generation == _generation && _ourTimestamp is not null)
        {
            if (await MainThread.InvokeOnMainThreadAsync(TryClear))
            {
                return;
            }

            await Task.Delay(RetryInterval);
        }
    }

    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(5);

    /// <summary>Returns <c>false</c> when the clipboard cannot be read right now.</summary>
    private bool TryClear()
    {
        if (_ourTimestamp is not { } ours || Manager is not { } manager)
        {
            return true;
        }

        if (!IsInForeground())
        {
            return false;
        }

        var current = manager.PrimaryClipDescription;
        if (current is not null && current.Label == Label && current.Timestamp == ours)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(28))
            {
                manager.ClearPrimaryClip();
            }
            else
            {
                manager.PrimaryClip = ClipData.NewPlainText("", "");
            }
        }

        // Cleared, replaced by something else, or already empty: nothing more to do.
        _ourTimestamp = null;
        return true;
    }

    private static bool IsInForeground() =>
        Platform.CurrentActivity is { } activity && !activity.IsFinishing && activity.HasWindowFocus;
}
