namespace Neapnote.Core.Backup;

/// <summary>Constants of the <c>.neapbak</c> container and its limits.</summary>
public static class BackupFormat
{
    public const string FileExtension = ".neapbak";
    public const string ContentType = "application/octet-stream";

    /// <summary>Version of the container (header and crypto).</summary>
    public const byte ContainerVersion = 1;

    /// <summary>Version of the JSON document inside.</summary>
    public const int DocumentVersion = 1;

    public const byte KdfPbkdf2Sha256 = 1;

    /// <summary>Iterations used for new files. The count is stored in the file, so it can be raised later.</summary>
    public const int DefaultIterations = 600_000;

    /// <summary>Accepted range when reading; protects against files that would make the device compute for hours.</summary>
    public const int MinIterations = 100_000;

    public const int MaxIterations = 5_000_000;

    public const int MaxFileBytes = 64 * 1024 * 1024;

    public const int MaxDecompressedBytes = 256 * 1024 * 1024;

    public const int MaxEntries = 500_000;

    public const int MaxHealthSamples = 2_000_000;

    /// <summary>Day values (one per day); far more than a lifetime of daily use.</summary>
    public const int MaxHealthDays = 100_000;

    public const int MaxSettingChars = 8 * 1024 * 1024;

    /// <summary>
    /// Raw health values are exported for this many months back; day values always for every day.
    /// A year of heart rate is ~120 MiB of plain JSON, half of <see cref="MaxDecompressedBytes"/>.
    /// </summary>
    public const int RawHealthMonths = 12;

    /// <summary>The settings a backup carries. <c>sys.*</c> and anything else is never exported or imported.</summary>
    public static readonly IReadOnlyList<string> SettingKeys =
    [
        "app.preferences",
        "app.modules",
        "app.customTags",
        "app.wallpaperImage",
        "app.health",
    ];

    public const string WallpaperSettingKey = "app.wallpaperImage";

    public const string CustomTagsSettingKey = "app.customTags";

    /// <summary>The settings a merge may write; preferences and modules always stay with the device.</summary>
    public static readonly IReadOnlyList<string> MergeSettingKeys = [CustomTagsSettingKey, WallpaperSettingKey];

    /// <summary>Reads at most <see cref="MaxFileBytes"/> from <paramref name="stream"/>.</summary>
    /// <exception cref="BackupException"><see cref="BackupFailure.TooLarge"/> if the stream is longer.</exception>
    public static async Task<byte[]> ReadFileAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > BackupFormat.MaxFileBytes)
            {
                throw new BackupException(BackupFailure.TooLarge);
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
