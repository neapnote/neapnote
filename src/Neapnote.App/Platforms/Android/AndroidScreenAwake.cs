using Android.Views;
using Neapnote.Core.Platform;
using Platform = Microsoft.Maui.ApplicationModel.Platform;

namespace Neapnote.App;

/// <summary>
/// Keeps the screen on with FLAG_KEEP_SCREEN_ON on the window of the current activity (no WAKE_LOCK permission). The
/// flag only holds while the app is visible; set and cleared on the main thread.
/// </summary>
internal sealed class AndroidScreenAwake : IScreenAwake
{
    private readonly ScreenAwakeCounter _counter = new(on =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (Platform.CurrentActivity?.Window is not { } window)
            {
                return;
            }

            if (on)
            {
                window.AddFlags(WindowManagerFlags.KeepScreenOn);
            }
            else
            {
                window.ClearFlags(WindowManagerFlags.KeepScreenOn);
            }
        }));

    public IDisposable KeepOn() => _counter.Acquire();
}
