using AndroidX.Core.View;
using Neapnote.Core.Platform;
using Platform = Microsoft.Maui.ApplicationModel.Platform;

namespace Neapnote.App;

/// <summary>Keeps the status and navigation bar icons readable on the theme: light icons on dark, dark on light.</summary>
internal sealed class AndroidSystemBars : ISystemBarsService
{
    public void SetDarkAppearance(bool isDark) =>
        MainThread.BeginInvokeOnMainThread(() => Apply(Platform.CurrentActivity, isDark));

    public static void Apply(Android.App.Activity? activity, bool isDark)
    {
        if (activity?.Window is not { DecorView: { } decor } window)
        {
            return;
        }

        var controller = WindowCompat.GetInsetsController(window, decor);
        if (controller is null)
        {
            return;
        }

        controller.AppearanceLightStatusBars = !isDark;
        controller.AppearanceLightNavigationBars = !isDark;
    }
}
