namespace Neapnote.Core.Tests;

/// <summary>
/// The text files of the public code: the folders src, tests and tools plus the build files at the root, without
/// build output.
/// </summary>
internal static class PublicSourceFiles
{
    private static readonly string[] Folders = ["src", "tests", "tools"];

    private static readonly string[] RootPatterns = ["*.props", "*.targets", "*.slnx"];

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".razor", ".js", ".css", ".csproj", ".props", ".targets", ".slnx", ".xml", ".resx", ".html", ".json",
        ".txt", ".svg", ".pro", ".java", ".xaml", ".py",
    };

    /// <summary>Files with code and comments; resources and legal texts hold translations on purpose.</summary>
    public static readonly HashSet<string> CodeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".razor", ".js", ".css", ".csproj", ".props", ".targets", ".xml", ".py", ".java",
    };

    /// <summary>The ignored folders of .gitignore that can lie below the scanned folders.</summary>
    private static readonly HashSet<string> SkippedFolders = new(StringComparer.Ordinal)
    {
        "bin", "obj", "TestResults", ".vs", ".idea", "App_Data", "node_modules",
    };

    public static IEnumerable<(string Path, string Relative)> Scan()
    {
        var root = RepositoryRoot();
        var files = RootPatterns.SelectMany(pattern => Directory.EnumerateFiles(root, pattern))
            .Concat(Folders.SelectMany(folder => EnumerateText(Path.Combine(root, folder))));

        return files.Select(path => (path, Path.GetRelativePath(root, path).Replace('\\', '/')));
    }

    /// <summary>Every line of the scanned files for which <paramref name="find"/> returns a hit, as "path:line: hit".</summary>
    public static List<string> Hits(Func<string, bool> fileFilter, Func<string, string?> find) =>
        Scan()
            .Where(file => fileFilter(file.Path))
            .SelectMany(file => File.ReadLines(file.Path)
                .Select((line, index) => (file.Relative, Line: index + 1, Hit: find(line))))
            .Where(hit => hit.Hit is not null)
            .Select(hit => $"{hit.Relative}:{hit.Line}: {hit.Hit}")
            .ToList();

    public static bool IsCode(string path) => CodeExtensions.Contains(Path.GetExtension(path));

    private static IEnumerable<string> EnumerateText(string folder)
    {
        if (!Directory.Exists(folder))
        {
            yield break;
        }

        foreach (var file in Directory.EnumerateFiles(folder))
        {
            if (TextExtensions.Contains(Path.GetExtension(file)))
            {
                yield return file;
            }
        }

        foreach (var sub in Directory.EnumerateDirectories(folder))
        {
            if (SkippedFolders.Contains(Path.GetFileName(sub)))
            {
                continue;
            }

            foreach (var file in EnumerateText(sub))
            {
                yield return file;
            }
        }
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Neapnote.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new FileNotFoundException("Neapnote.slnx");
    }
}
