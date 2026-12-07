using Android.App;
using Android.Content;
using Android.Content.Res;
using Android.Text.Format;
using Neapnote.Core.Platform;
using Platform = Microsoft.Maui.ApplicationModel.Platform;

namespace Neapnote.App;

/// <summary>Android's own clock dialog. The dialog of a time input in the WebView cannot be changed and offers "Clear" as well.</summary>
internal sealed class AndroidTimePicker : ITimePickerService
{
    public bool IsAvailable => true;

    public Task<TimeOnly?> PickAsync(TimeOnly initial)
    {
        var result = new TaskCompletionSource<TimeOnly?>(TaskCreationOptions.RunContinuationsAsynchronously);
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (Platform.CurrentActivity is not { } activity)
            {
                result.TrySetResult(null);
                return;
            }

            var dialog = new TimePickerDialog(
                activity,
                (_, e) => result.TrySetResult(new TimeOnly(e.HourOfDay, e.Minute)),
                initial.Hour,
                initial.Minute,
                DateFormat.Is24HourFormat(activity));

            // OK reports the time first, so this only decides for Cancel, Back and a tap outside.
            dialog.DismissEvent += (_, _) => result.TrySetResult(null);
            dialog.Show();

            // The buttons of this dialog came out faded on the theme; they take the accent color of the Ui instead.
            var night = (activity.Resources?.Configuration?.UiMode & UiMode.NightMask) == UiMode.NightYes;
            var accent = Android.Graphics.Color.ParseColor(night ? "#7fd1c4" : "#0f766e");
            dialog.GetButton((int)DialogButtonType.Positive)?.SetTextColor(accent);
            dialog.GetButton((int)DialogButtonType.Negative)?.SetTextColor(accent);
        });
        return result.Task;
    }
}
