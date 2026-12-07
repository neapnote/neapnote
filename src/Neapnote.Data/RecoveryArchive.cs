using System.Globalization;

namespace Neapnote.Data;

/// <summary>
/// The folder <c>unreadable/</c> next to the database. It holds two kinds of sets, each limited on
/// its own: data set aside after a key mismatch (<c>&lt;UTC time&gt;/</c>) and the safety copies made before a
/// restore replaces everything (<c>&lt;UTC time&gt;-restore/</c>). Pruning one kind never touches the other, so
/// restores can never push out a key-mismatch archive.
/// </summary>
internal static class RecoveryArchive
{
    public const string FolderName = "unreadable";
    public const string RestoreSuffix = "-restore";

    public enum Kind
    {
        KeyMismatch,
        Restore,
    }

    public static string Root(NeapnoteDatabaseOptions options) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(options.DatabasePath))!, FolderName);

    private const string TimeFormat = "yyyyMMdd'T'HHmmssfff'Z'";

    public static string Directory(NeapnoteDatabaseOptions options, Kind kind, DateTimeOffset now)
    {
        var name = now.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture);
        return Path.Combine(Root(options), kind == Kind.Restore ? name + RestoreSuffix : name);
    }

    /// <summary>
    /// Keeps the newest <paramref name="keep"/> sets of <paramref name="kind"/> (names sort by time) and never
    /// removes <paramref name="current"/>. Sets of the other kind stay untouched.
    /// </summary>
    public static void Prune(NeapnoteDatabaseOptions options, Kind kind, int keep, string current)
    {
        var root = Root(options);
        if (!System.IO.Directory.Exists(root))
        {
            return;
        }

        foreach (var old in System.IO.Directory.GetDirectories(root)
                     .Where(d => KindOf(d) == kind)
                     .Where(d => !string.Equals(d, current, StringComparison.Ordinal))
                     .OrderByDescending(d => d, StringComparer.Ordinal)
                     .Skip(keep - 1))
        {
            System.IO.Directory.Delete(old, recursive: true);
        }
    }

    /// <summary>The sets of <paramref name="kind"/>, oldest first; none when the folder does not exist.</summary>
    public static IReadOnlyList<string> Sets(NeapnoteDatabaseOptions options, Kind kind)
    {
        var root = Root(options);
        return System.IO.Directory.Exists(root)
            ? [.. System.IO.Directory.GetDirectories(root).Where(d => KindOf(d) == kind).Order(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>When the set was made, from its name; <c>null</c> for a name this app did not write.</summary>
    public static DateTimeOffset? CreatedUtc(string directory)
    {
        var name = Path.GetFileName(directory);
        if (name.EndsWith(RestoreSuffix, StringComparison.Ordinal))
        {
            name = name[..^RestoreSuffix.Length];
        }

        return DateTime.TryParseExact(name, TimeFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var created)
            ? new DateTimeOffset(created, TimeSpan.Zero)
            : null;
    }

    /// <summary>Bytes of all files in <paramref name="directory"/>.</summary>
    public static long SizeOf(string directory) =>
        new DirectoryInfo(directory).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);

    public static Kind KindOf(string directory) =>
        Path.GetFileName(directory).EndsWith(RestoreSuffix, StringComparison.Ordinal) ? Kind.Restore : Kind.KeyMismatch;
}
