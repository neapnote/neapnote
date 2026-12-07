using Android.App;
using AndroidX.Core.View;
using Neapnote.Core.Platform;

namespace Neapnote.App;

/// <summary>
/// Measures the system bars, the display cutout and the keyboard. The keyboard shrinks the window by padding the
/// content view (edge-to-edge no longer resizes it), everything else goes to the Ui as CSS insets.
/// </summary>
internal sealed class InsetsListener(Activity activity, AndroidSystemInsets target)
    : Java.Lang.Object, IOnApplyWindowInsetsListener
{
    public WindowInsetsCompat? OnApplyWindowInsets(Android.Views.View? v, WindowInsetsCompat? insets)
    {
        if (v is null || insets is null)
        {
            return insets;
        }

        var bars = insets.GetInsets(WindowInsetsCompat.Type.SystemBars() | WindowInsetsCompat.Type.DisplayCutout());
        var ime = insets.GetInsets(WindowInsetsCompat.Type.Ime());
        var density = v.Resources?.DisplayMetrics?.Density ?? 1f;

        if (bars is not null && ime is not null)
        {
            var result = InsetsCalculator.Compute(
                new RawInsets(bars.Top, bars.Right, bars.Bottom, bars.Left),
                ime.Bottom,
                insets.IsVisible(WindowInsetsCompat.Type.Ime()),
                density);
            activity.FindViewById(Android.Resource.Id.Content)?.SetPadding(0, 0, 0, result.ContentPaddingBottomPx);
            target.Update(result.Css);
        }

        return ViewCompat.OnApplyWindowInsets(v, insets) ?? insets;
    }
}
