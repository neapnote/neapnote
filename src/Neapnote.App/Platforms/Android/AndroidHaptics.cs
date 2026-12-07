using Android.Views;
using Neapnote.Core.Platform;
using Platform = Microsoft.Maui.ApplicationModel.Platform;

namespace Neapnote.App;

/// <summary>
/// Haptic feedback through the view of the window, without the VIBRATE permission. It never passes
/// FLAG_IGNORE_GLOBAL_SETTING: when touch feedback is off in the system, Android performs nothing.
/// </summary>
internal sealed class AndroidHaptics : IHapticsService
{
    public void Perform(HapticKind kind) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (Platform.CurrentActivity?.Window?.DecorView is { } view)
            {
                view.PerformHapticFeedback(ToConstant(kind));
            }
        });

    private static FeedbackConstants ToConstant(HapticKind kind) => kind switch
    {
        HapticKind.Tick => FeedbackConstants.ClockTick,
        HapticKind.Confirm => OperatingSystem.IsAndroidVersionAtLeast(30) ? FeedbackConstants.Confirm : FeedbackConstants.LongPress,
        _ => FeedbackConstants.VirtualKey,
    };
}
