namespace Neapnote.Data.Keys;

/// <summary>
/// Creates a file that either appears complete or not at all: write to a temp file, flush to disk, rename.
/// An existing target is never replaced. Limit: the BCL cannot fsync the directory, so a power loss right after
/// the rename may lose the file; the caller treats a missing file as "not created".
/// </summary>
internal static class AtomicFile
{
    /// <param name="beforeRename">Test hook between flush and rename.</param>
    /// <exception cref="IOException">The target already exists.</exception>
    public static void WriteNew(string path, byte[] content, Action? beforeRename = null)
    {
        if (File.Exists(path))
        {
            throw new IOException("The file already exists.");
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var temp = path + ".tmp";

        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None,
                   4096, FileOptions.WriteThrough))
        {
            stream.Write(content);
            stream.Flush(flushToDisk: true);
        }

        beforeRename?.Invoke();
        File.Move(temp, path, overwrite: false);
    }
}
