using Android.Content;
using AndroidX.Activity;
using AndroidX.Activity.Result;
using AndroidX.Activity.Result.Contract;
using Neapnote.Core.Backup;
using Neapnote.Core.Platform;
using Application = Android.App.Application;
using PendingResult = Neapnote.App.SharedFiles.PendingResult;

namespace Neapnote.App;

/// <summary>
/// Save and share of backup files. Saving goes through the system save dialog
/// (<c>ACTION_CREATE_DOCUMENT</c>) and writes straight to the chosen document. Sharing needs a file: the already
/// encrypted <c>.neapbak</c> is put into <c>cacheDir/share/</c> (<see cref="SharedFiles"/>), and the receiving app
/// gets a read grant for that one URI. Picking a file for the
/// import goes through an <c>ACTION_OPEN_DOCUMENT</c> intent and reads the chosen document straight into memory, without a copy
/// in the cache and without keeping a permission for it.
/// </summary>
internal sealed class AndroidFileShareService : IFileShareService
{
    private const string ContentType = "application/octet-stream";

    private static readonly PendingResult Create = new(result => result as Android.Net.Uri);
    private static readonly PendingResult Open = new(result =>
        result is ActivityResult { ResultCode: (int)Android.App.Result.Ok } done ? done.Data?.Data : null);
    private static ActivityResultLauncher? _createLauncher;
    private static ActivityResultLauncher? _openLauncher;

    public bool IsAvailable => true;

    /// <summary>Must run in <c>OnCreate</c> of the activity, before it is started.</summary>
    public static void Register(ComponentActivity activity)
    {
        _createLauncher = activity.RegisterForActivityResult(new ActivityResultContracts.CreateDocument(ContentType), Create);
        // A plain intent instead of the OpenDocument contract: that one takes a Java String[] as input, which has no
        // typed binding and would need a raw JNI array.
        _openLauncher = activity.RegisterForActivityResult(new ActivityResultContracts.StartActivityForResult(), Open);
    }

    public async Task<bool> SaveAsync(string fileName, byte[] content, CancellationToken cancellationToken = default)
    {
        Guard(fileName);
        var uri = await SharedFiles.LaunchAsync(Create, () => _createLauncher, new Java.Lang.String(fileName));
        if (uri is null)
        {
            return false;
        }

        await Task.Run(() => SharedFiles.WriteDocument(uri, content, "backup"), cancellationToken);
        return true;
    }

    public async Task ShareAsync(string fileName, byte[] content, CancellationToken cancellationToken = default)
    {
        Guard(fileName);
        var uri = await Task.Run(() =>
        {
            var file = SharedFiles.NewShareFile(fileName);
            File.WriteAllBytes(file.AbsolutePath, content);
            return SharedFiles.UriFor(file);
        }, cancellationToken);

        await SharedFiles.StartShareAsync(uri, fileName, ContentType);
    }

    /// <summary>
    /// Opens the system file dialog. The backup has no registered type, so every file is offered; the format check
    /// rejects anything else (cloud providers sometimes drop the extension). The content is read into memory, at
    /// most <see cref="BackupFormat.MaxFileBytes"/>, off the main thread.
    /// </summary>
    /// <exception cref="BackupException"><see cref="BackupFailure.TooLarge"/> if the file is longer.</exception>
    public async Task<PickedFile?> PickAsync(CancellationToken cancellationToken = default)
    {
        // Same as the OpenDocument contract: openable documents of any type, a one-time read grant only.
        using var open = new Intent(Intent.ActionOpenDocument);
        open.AddCategory(Intent.CategoryOpenable);
        open.SetType("*/*");
        var uri = await SharedFiles.LaunchAsync(Open, () => _openLauncher, open);
        if (uri is null)
        {
            return null;
        }

        return await Task.Run(async () =>
        {
            var resolver = Application.Context.ContentResolver!;
            await using var input = resolver.OpenInputStream(uri)
                ?? throw new IOException("The chosen document could not be opened.");
            var content = await BackupFormat.ReadFileAsync(input, cancellationToken);
            return new PickedFile(DisplayName(resolver, uri), new MemoryStream(content, writable: false));
        }, cancellationToken);
    }

    private static string DisplayName(ContentResolver resolver, Android.Net.Uri uri)
    {
        try
        {
            using var cursor = resolver.Query(uri, [Android.Provider.IOpenableColumns.DisplayName], null, null, null);
            if (cursor is not null && cursor.MoveToFirst())
            {
                return cursor.GetString(0) ?? "";
            }
        }
        catch (Exception ex) when (ex is Java.Lang.Throwable or IOException)
        {
            // The name is only shown; the content decides.
        }

        return "";
    }

    private static void Guard(string fileName)
    {
        if (!ShareGuard.IsAllowed(fileName))
        {
            throw new ArgumentException("Only backup files may leave the app.", nameof(fileName));
        }
    }
}
