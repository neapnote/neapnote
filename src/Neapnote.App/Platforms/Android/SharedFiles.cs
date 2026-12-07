using Android.Content;
using AndroidX.Activity.Result;
using Application = Android.App.Application;
using FileProvider = AndroidX.Core.Content.FileProvider;

namespace Neapnote.App;

/// <summary>
/// What sharing and saving have in common (backup, report and CSV): the share folder
/// <c>cacheDir/share/</c>, the only one the own FileProvider serves, emptied when the person opens the app and before
/// every share (not right after, because Android does not tell when the receiver has finished reading; a process start
/// for the receiver, a reminder or after a reboot only removes files older than a day); the share dialog for one file with a
/// read grant for that one URI; the system save dialog and the write straight into the chosen document. Callers check
/// the name with <see cref="Neapnote.Core.Platform.ShareGuard"/> first.
/// </summary>
internal static class SharedFiles
{
    internal const string ShareAuthority = "app.neapnote.share";

    public static Java.IO.File ShareDirectory => new(Application.Context.CacheDir, "share");

    /// <summary>How long a shared file may wait for its receiver when the app is not opened again.</summary>
    internal static readonly TimeSpan StaleAfter = TimeSpan.FromHours(24);

    /// <summary>
    /// Removes everything left from an earlier share. Called when the person opens the app and before a share; failures
    /// are ignored.
    /// </summary>
    public static void CleanShareDirectory() => Clean(_ => true);

    /// <summary>
    /// Removes files older than <see cref="StaleAfter"/>. Called at every process start: Android also starts the process
    /// for a receiver that reads a shared file later, which must still find it.
    /// </summary>
    public static void CleanStaleShareFiles(DateTimeOffset utcNow)
    {
        var limit = (utcNow - StaleAfter).ToUnixTimeMilliseconds();
        Clean(file => file.LastModified() < limit);
    }

    private static void Clean(Func<Java.IO.File, bool> remove)
    {
        try
        {
            if (ShareDirectory.ListFiles() is { } files)
            {
                foreach (var file in files)
                {
                    if (remove(file))
                    {
                        file.Delete();
                    }
                }
            }
        }
        catch (Exception ex) when (ex is Java.Lang.Throwable or IOException)
        {
            // The folder is private to the app; whatever stays goes at the next opening or share.
        }
    }

    /// <summary>An empty share folder with a place for <paramref name="fileName"/> (the file itself is not created).</summary>
    public static Java.IO.File NewShareFile(string fileName)
    {
        CleanShareDirectory();
        var directory = ShareDirectory;
        directory.Mkdirs();
        return new Java.IO.File(directory, fileName);
    }

    public static Android.Net.Uri UriFor(Java.IO.File file) =>
        FileProvider.GetUriForFile(Application.Context, ShareAuthority, file)!;

    /// <summary>
    /// The share dialog for one file: only the stream and its type, no subject and no text, no own title for the app
    /// choice (Android shows its own).
    /// </summary>
    public static Task StartShareAsync(Android.Net.Uri uri, string fileName, string contentType) =>
        MainThread.InvokeOnMainThreadAsync(() =>
        {
            var send = new Intent(Intent.ActionSend);
            send.SetType(contentType);
            send.PutExtra(Intent.ExtraStream, uri);
            send.ClipData = ClipData.NewRawUri(fileName, uri);
            send.AddFlags(ActivityFlags.GrantReadUriPermission);

            var chooser = Intent.CreateChooser(send, (string?)null)!;
            chooser.AddFlags(ActivityFlags.GrantReadUriPermission);
            var activity = Platform.CurrentActivity
                ?? throw new InvalidOperationException("No activity to show the share dialog.");
            activity.StartActivity(chooser);
        });

    /// <summary>Launches a registered dialog; <c>null</c> when it was cancelled.</summary>
    public static Task<Android.Net.Uri?> LaunchAsync(PendingResult slot, Func<ActivityResultLauncher?> launcher,
        Java.Lang.Object input)
    {
        var pending = new TaskCompletionSource<Android.Net.Uri?>(TaskCreationOptions.RunContinuationsAsynchronously);
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (launcher() is not { } registered)
            {
                pending.TrySetException(new InvalidOperationException("The file dialog is not registered with the activity."));
                return;
            }

            // A dialog that is still open (the activity came back without a result) counts as cancelled.
            slot.Replace(pending);
            registered.Launch(input);
        });
        return pending.Task;
    }

    /// <summary>
    /// Writes <paramref name="content"/> into the chosen document. On a failure the document is deleted, so nothing
    /// empty or partial stays behind under a name that looks complete; the exception names only the failure type.
    /// </summary>
    public static void WriteDocument(Android.Net.Uri uri, byte[] content, string what)
    {
        var resolver = Application.Context.ContentResolver!;
        try
        {
            // "wt": truncate, in case the person chose an existing document.
            using var output = resolver.OpenOutputStream(uri, "wt")
                ?? throw new IOException("The chosen document could not be opened.");
            output.Write(content, 0, content.Length);
            output.Flush();
        }
        catch (Exception ex) when (ex is Java.Lang.Throwable or IOException)
        {
            try
            {
                Android.Provider.DocumentsContract.DeleteDocument(resolver, uri);
            }
            catch (Exception cleanup) when (cleanup is Java.Lang.Throwable or IOException)
            {
                // The provider may not support deleting; the save is reported as failed either way.
            }

            throw new IOException($"Writing the {what} failed ({ex.GetType().Name}).");
        }
    }

    /// <summary>One dialog kind: at most one waiting caller, completed by the activity result.</summary>
    internal sealed class PendingResult(Func<Java.Lang.Object?, Android.Net.Uri?> toUri)
        : Java.Lang.Object, IActivityResultCallback
    {
        private TaskCompletionSource<Android.Net.Uri?>? _pending;

        public void Replace(TaskCompletionSource<Android.Net.Uri?> pending) =>
            Interlocked.Exchange(ref _pending, pending)?.TrySetResult(null);

        public void OnActivityResult(Java.Lang.Object? result) =>
            Interlocked.Exchange(ref _pending, null)?.TrySetResult(toUri(result));
    }
}
