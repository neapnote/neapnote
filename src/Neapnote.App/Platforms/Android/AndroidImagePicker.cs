using Android.Content;
using Android.Graphics;
using AndroidX.Activity;
using AndroidX.Activity.Result;
using AndroidX.Activity.Result.Contract;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;
using ExifInterface = Android.Media.ExifInterface;
using PendingResult = Neapnote.App.SharedFiles.PendingResult;
using Stream = System.IO.Stream;

namespace Neapnote.App;

/// <summary>
/// The system photo picker: no permission, and the app gets a content URI instead of a copy in its
/// cache. The picture is read, turned upright, scaled and encoded as JPEG in memory only; nothing goes to disk.
/// </summary>
internal sealed class AndroidImagePicker : IImagePickerService
{
    private static readonly PendingResult Pick = new(result => result as Android.Net.Uri);
    private static ActivityResultLauncher? _launcher;

    public bool IsAvailable => true;

    /// <summary>Must run in <c>OnCreate</c> of the activity, before it is started.</summary>
    public static void Register(ComponentActivity activity) =>
        _launcher = activity.RegisterForActivityResult(new ActivityResultContracts.PickVisualMedia(), Pick);

    public async Task<byte[]?> PickAsync(CancellationToken cancellationToken = default)
    {
        var uri = await LaunchAsync();
        return uri is null ? null : await Task.Run(() => Read(uri), cancellationToken);
    }

    private static Task<Android.Net.Uri?> LaunchAsync()
    {
        var request = new PickVisualMediaRequest.Builder()
            .SetMediaType(ActivityResultContracts.PickVisualMedia.ImageOnly.Instance)
            .Build();
        return SharedFiles.LaunchAsync(Pick, () => _launcher, request);
    }

    private static byte[] Read(Android.Net.Uri uri)
    {
        try
        {
            var source = ReadAll(uri);
            return Scale(source);
        }
        catch (ImageUnreadableException)
        {
            throw;
        }
        catch (Exception ex) when (ex is Java.Lang.Throwable or IOException)
        {
            throw new ImageUnreadableException($"The picture could not be read ({ex.GetType().Name}).");
        }
    }

    private static byte[] ReadAll(Android.Net.Uri uri)
    {
        using var input = Android.App.Application.Context.ContentResolver!.OpenInputStream(uri)
            ?? throw new ImageUnreadableException("The picture could not be opened.");
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = input.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > WallpaperImage.MaxSourceBytes)
            {
                throw new ImageUnreadableException("The picture file is too large.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static byte[] Scale(byte[] source)
    {
        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeByteArray(source, 0, source.Length, bounds);
        if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0)
        {
            throw new ImageUnreadableException("The file is not a picture.");
        }

        var options = new BitmapFactory.Options { InSampleSize = WallpaperImage.SampleSize(bounds.OutWidth, bounds.OutHeight) };
        var decoded = BitmapFactory.DecodeByteArray(source, 0, source.Length, options)
            ?? throw new ImageUnreadableException("The picture could not be decoded.");
        Bitmap? upright = null;
        try
        {
            var orientation = Orientation(source);
            var turned = orientation is 5 or 6 or 7 or 8;
            var width = turned ? decoded.Height : decoded.Width;
            var height = turned ? decoded.Width : decoded.Height;
            var scale = WallpaperImage.TargetSize(width, height).Width / (float)width;

            using var matrix = new Matrix();
            Turn(matrix, orientation);
            matrix.PostScale(scale, scale);
            upright = Bitmap.CreateBitmap(decoded, 0, 0, decoded.Width, decoded.Height, matrix, true)!;

            using var output = new MemoryStream();
            if (!upright.Compress(Bitmap.CompressFormat.Jpeg!, WallpaperImage.JpegQuality, output))
            {
                throw new ImageUnreadableException("The picture could not be encoded.");
            }

            return output.ToArray();
        }
        finally
        {
            if (upright is not null && !ReferenceEquals(upright, decoded))
            {
                upright.Recycle();
                upright.Dispose();
            }

            decoded.Recycle();
            decoded.Dispose();
        }
    }

    /// <summary>The EXIF orientation, 1 (upright) when there is none.</summary>
    private static int Orientation(byte[] source)
    {
        using Stream stream = new MemoryStream(source, writable: false);
        return new ExifInterface(stream).GetAttributeInt(ExifInterface.TagOrientation, 1);
    }

    // The EXIF orientations 2–8 as rotation and mirror; the bitmap is created from the transformed bounds.
    private static void Turn(Matrix matrix, int orientation)
    {
        switch (orientation)
        {
            case 2:
                matrix.SetScale(-1, 1);
                break;
            case 3:
                matrix.SetRotate(180);
                break;
            case 4:
                matrix.SetScale(1, -1);
                break;
            case 5:
                matrix.SetRotate(90);
                matrix.PostScale(-1, 1);
                break;
            case 6:
                matrix.SetRotate(90);
                break;
            case 7:
                matrix.SetRotate(-90);
                matrix.PostScale(-1, 1);
                break;
            case 8:
                matrix.SetRotate(-90);
                break;
        }
    }
}
