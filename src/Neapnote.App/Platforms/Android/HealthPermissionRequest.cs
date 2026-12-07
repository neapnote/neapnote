using Android.App;

namespace Neapnote.App;

/// <summary>
/// Asks for health permissions with <c>RequestPermissions</c>; from Android 14 the system shows the Health Connect
/// dialog (it needs the activity alias for <c>VIEW_PERMISSION_USAGE</c> in the manifest). <see cref="MainActivity"/>
/// forwards the result.
/// </summary>
internal static class HealthPermissionRequest
{
    public const int RequestCode = 0x4843; // "HC"

    private static TaskCompletionSource? _pending;

    public static Task RequestAsync(string[] permissions)
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (Platform.CurrentActivity is not { } activity)
            {
                pending.TrySetResult();
                return;
            }

            // A request still open (the activity came back without a result) counts as answered.
            Interlocked.Exchange(ref _pending, pending)?.TrySetResult();
            activity.RequestPermissions(permissions, RequestCode);
        });
        return pending.Task;
    }

    /// <summary>Called from <c>MainActivity.OnRequestPermissionsResult</c>; the granted set is read afresh by the caller.</summary>
    public static void OnResult(int requestCode)
    {
        if (requestCode == RequestCode)
        {
            Interlocked.Exchange(ref _pending, null)?.TrySetResult();
        }
    }
}
