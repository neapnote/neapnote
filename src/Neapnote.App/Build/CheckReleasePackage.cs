#nullable enable
// Checks a Release manifest and the finished store bundle (AAB). Compiled by RoslynCodeTaskFactory for the build and,
// without the task class, into the tests, so the rules can be tried with wrong examples. The task is compiled against
// the reference assemblies of MSBuild, so this file keeps to APIs that netstandard has: arrays, BitConverter, ZipArchive,
// GZipStream, Regex, no spans. System.Text.Json is not there, so the few numbers of the R8 report are read with a
// regular expression, and parsed and printed with the invariant culture, so a German build machine reads "72.55" too.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

/// <summary>What a Release manifest must say.</summary>
public sealed class ReleaseManifestExpectations
{
    public ReleaseManifestExpectations(string package, string versionName, string versionCode, string minSdk, string targetSdk,
        IReadOnlyCollection<string> allowedPermissions, string shareProvider)
    {
        Package = package;
        VersionName = versionName;
        VersionCode = versionCode;
        MinSdk = minSdk;
        TargetSdk = targetSdk;
        AllowedPermissions = allowedPermissions;
        ShareProvider = shareProvider;
    }

    public string Package { get; }

    public string VersionName { get; }

    public string VersionCode { get; }

    public string MinSdk { get; }

    public string TargetSdk { get; }

    public IReadOnlyCollection<string> AllowedPermissions { get; }

    /// <summary>The authority of the only provider that may grant URIs or be exported.</summary>
    public string ShareProvider { get; }
}

/// <summary>
/// The rules for a Release manifest, the merged one of the build as well as the one bundletool prints from the bundle.
/// </summary>
public static class ReleaseManifestRules
{
    public const string PermissionUsageAction = "android.intent.action.VIEW_PERMISSION_USAGE";
    public const string PermissionUsageGuard = "android.permission.START_VIEW_PERMISSION_USAGE";

    private static readonly XNamespace Android = "http://schemas.android.com/apk/res/android";

    public static List<string> Check(XDocument manifest, ReleaseManifestExpectations expected)
    {
        var errors = new List<string>();
        var root = manifest.Root;
        if (root is null || root.Name.LocalName != "manifest")
        {
            errors.Add("the document is not an Android manifest.");
            return errors;
        }

        Expect(errors, "package", (string?)root.Attribute("package"), expected.Package);
        Expect(errors, "versionName", Attr(root, "versionName"), expected.VersionName);
        Expect(errors, "versionCode", Attr(root, "versionCode"), expected.VersionCode);
        var sdk = root.Element("uses-sdk");
        Expect(errors, "minSdkVersion", sdk is null ? null : Attr(sdk, "minSdkVersion"), expected.MinSdk);
        Expect(errors, "targetSdkVersion", sdk is null ? null : Attr(sdk, "targetSdkVersion"), expected.TargetSdk);

        // Compared like an MSBuild Exclude, without regard to case.
        var allowed = new HashSet<string>(expected.AllowedPermissions, StringComparer.OrdinalIgnoreCase);
        var unexpected = root.Elements()
            .Where(e => e.Name.LocalName == "uses-permission" || e.Name.LocalName == "uses-permission-sdk-23")
            .Select(e => Attr(e, "name") ?? "")
            .Where(p => !allowed.Contains(p))
            .ToList();
        if (unexpected.Count > 0)
        {
            errors.Add("permissions that are not on the allowlist: " + string.Join(", ", unexpected)
                + ". INTERNET must never be in the release: the app makes no network access.");
        }

        var application = root.Element("application");
        var components = application?.Elements().ToList() ?? new List<XElement>();
        var granting = components
            .Where(e => e.Name.LocalName == "provider")
            .Where(p => IsTrue(Attr(p, "grantUriPermissions")) || IsTrue(Attr(p, "exported")))
            .Select(p => Attr(p, "authorities") ?? "(no authority)")
            .ToList();
        if (granting.Count != 1 || granting[0] != expected.ShareProvider)
        {
            errors.Add($"only the provider {expected.ShareProvider} may grant or export URIs, found: "
                + (granting.Count == 0 ? "none" : string.Join(", ", granting)) + ".");
        }

        // Health Connect: the exported activity for the permission usage must be startable by the system only;
        // without such an activity, Android 14+ shows no permission dialog.
        var usage = components
            .Where(e => e.Name.LocalName == "activity" || e.Name.LocalName == "activity-alias")
            .Where(e => e.Elements("intent-filter").Elements("action").Any(a => Attr(a, "name") == PermissionUsageAction))
            .ToList();
        if (usage.Count == 0)
        {
            errors.Add("no activity handles VIEW_PERMISSION_USAGE; Android 14+ would show no Health Connect permission dialog.");
        }

        foreach (var activity in usage.Where(a => Attr(a, "permission") != PermissionUsageGuard))
        {
            errors.Add($"{Attr(activity, "name")} handles VIEW_PERMISSION_USAGE without android:permission=\"{PermissionUsageGuard}\".");
        }

        return errors;
    }

    /// <summary>The permissions the manifest asks for, for the summary of a passed check.</summary>
    public static IEnumerable<string> Permissions(XDocument manifest) =>
        manifest.Root?.Elements()
            .Where(e => e.Name.LocalName == "uses-permission" || e.Name.LocalName == "uses-permission-sdk-23")
            .Select(e => Attr(e, "name") ?? "") ?? Enumerable.Empty<string>();

    private static string? Attr(XElement element, string name) => (string?)element.Attribute(Android + name);

    private static bool IsTrue(string? value) => string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

    private static void Expect(List<string> errors, string what, string? found, string expected)
    {
        if (found != expected)
        {
            errors.Add($"{what} is \"{found ?? "(missing)"}\", expected \"{expected}\".");
        }
    }
}

/// <summary>What a check of the bundle found, besides its errors.</summary>
public sealed class ReleasePackageScan
{
    public List<string> Errors { get; } = new List<string>();

    public int Entries { get; set; }

    public int Assemblies { get; set; }

    public int NativeLibraries { get; set; }

    /// <summary>The share of the Java code R8 obfuscated, in percent, as Play shows it before rounding.</summary>
    public double? Obfuscated { get; set; }

    /// <summary>The share of the Java code R8 optimized, in percent.</summary>
    public double? Optimized { get; set; }

    /// <summary>The share of the Java code R8 removed, in percent.</summary>
    public double? Shrunk { get; set; }
}

/// <summary>
/// The rules for the finished bundle: unsigned, native libraries aligned for 16 KB pages, and nothing of the build
/// machine or the repository in it. Every entry is read, and so is every compressed assembly inside an entry.
/// </summary>
public static class ReleasePackageRules
{
    /// <summary>The page size the native libraries must be aligned for (Android 15+ devices with 16 KB pages).</summary>
    public const long PageAlignment = 16384;

    /// <summary>
    /// The names under which Neapnote.DevTools would ship: an assembly name or reference ends with a zero byte in the
    /// metadata, and the file name of an assembly. Free text that only mentions the project, like the third-party
    /// notices, does not match.
    /// </summary>
    public static readonly string[] DevToolsMarkers = { "Neapnote.DevTools\0", "Neapnote.DevTools.dll" };

    /// <summary>The native library that holds the assemblies, each compressed as one "XALZ" block.</summary>
    public const string AssemblyStore = "libassembly-store.so";

    /// <summary>
    /// What R8 leaves in the bundle: the mapping of renamed members, which Play needs for readable stack traces, and
    /// its report, from which Play reads how far the Java code is shrunk, optimized and obfuscated. Without them the
    /// build fell back to D8 and the Java code went out unshrunk.
    /// </summary>
    public static readonly string[] R8Metadata =
    {
        "BUNDLE-METADATA/com.android.tools.build.obfuscation/proguard.map",
        "BUNDLE-METADATA/com.android.tools/r8.json",
    };

    /// <summary>
    /// The least share, in percent, that R8 must reach in each of obfuscation, optimization and shrinking. Below it,
    /// in any one of them, Google Play reports the app as too little optimized.
    /// </summary>
    public const double MinimumR8Percentage = 25;

    private static readonly Regex R8Stats = new Regex("\"stats\"\\s*:\\s*\\{([^{}]*)\\}", RegexOptions.CultureInvariant);

    private static readonly byte[] CompressedAssemblyMagic = Encoding.ASCII.GetBytes("XALZ");
    private static readonly string[] NestedArchiveExtensions = { ".zip", ".jar", ".apk", ".aab", ".apks", ".br" };
    private static readonly string[] SignatureExtensions = { ".SF", ".RSA", ".DSA", ".EC" };

    /// <param name="package">The bundle, a zip file.</param>
    /// <param name="expectedAbis">The ABIs the bundle must hold native libraries for, and no others.</param>
    /// <param name="forbiddenTexts">Texts that must not occur anywhere, searched as UTF-8 and UTF-16.</param>
    /// <param name="ownCommits">Every commit id of the repository; none may occur, in full or as a "+" suffix.</param>
    public static ReleasePackageScan Check(Stream package, IReadOnlyCollection<string> expectedAbis,
        IReadOnlyCollection<string> forbiddenTexts, IReadOnlyCollection<string> ownCommits)
    {
        var scan = new ReleasePackageScan();
        var patterns = forbiddenTexts.Concat(DevToolsMarkers).Where(t => t.Length > 0)
            .SelectMany(t => new[] { (Text: t, Bytes: Encoding.UTF8.GetBytes(t)), (Text: t, Bytes: Encoding.Unicode.GetBytes(t)) })
            .ToList();
        var commits = new CommitIndex(ownCommits);
        var abis = new HashSet<string>(StringComparer.Ordinal);
        var storeAbis = new HashSet<string>(StringComparer.Ordinal);
        var javaResources = 0;
        var r8Metadata = new HashSet<string>(StringComparer.Ordinal);

        using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        foreach (var entry in zip.Entries)
        {
            scan.Entries++;
            var name = entry.FullName;
            if (name.StartsWith("base/root/", StringComparison.Ordinal))
            {
                javaResources++;
            }

            if (R8Metadata.Contains(name))
            {
                r8Metadata.Add(name);
            }

            var isR8Report = name == R8Metadata[1];

            if (name.IndexOf("sourcelink", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                scan.Errors.Add($"{name}: Source Link data in the bundle.");
            }

            if (IsSignatureFile(name))
            {
                scan.Errors.Add($"{name}: the bundle is signed; it must leave the build unsigned.");
            }

            if (NestedArchiveExtensions.Any(x => name.EndsWith(x, StringComparison.OrdinalIgnoreCase)))
            {
                scan.Errors.Add($"{name}: a nested archive, whose content the check cannot read.");
                continue;
            }

            if (name.EndsWith("/", StringComparison.Ordinal))
            {
                continue;
            }

            byte[] content;
            using (var stream = entry.Open())
            {
                content = ReadAll(stream);
            }

            if (content.Length >= 4 && content[0] == (byte)'P' && content[1] == (byte)'K' && content[2] == 3 && content[3] == 4)
            {
                scan.Errors.Add($"{name}: a nested zip archive, whose content the check cannot read.");
                continue;
            }

            if (isR8Report)
            {
                ReadR8Report(name, content, scan);
            }

            if (name.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
            {
                content = Gunzip(content, name, scan.Errors);
            }

            var abi = NativeLibraryAbi(name);
            if (abi is not null)
            {
                abis.Add(abi);
                scan.NativeLibraries++;
                CheckElf(name, content, scan.Errors);
            }

            Search(name, content, patterns, commits, scan.Errors);
            if (name.EndsWith("/" + AssemblyStore, StringComparison.Ordinal))
            {
                if (abi is not null)
                {
                    storeAbis.Add(abi);
                }

                SearchCompressedAssemblies(name, content, patterns, commits, scan);
            }
        }

        // An incremental build of the bundle has been seen to leave out the Java resources of the libraries.
        if (javaResources == 0)
        {
            scan.Errors.Add("no Java resources under base/root/; build the bundle with -t:Rebuild.");
        }

        foreach (var missing in R8Metadata.Where(m => !r8Metadata.Contains(m)))
        {
            scan.Errors.Add($"no {missing}: R8 did not run, so the Java code is neither shrunk nor obfuscated.");
        }

        foreach (var missing in expectedAbis.Where(a => !abis.Contains(a)))
        {
            scan.Errors.Add($"no native libraries for {missing}.");
        }

        // Without the store the assemblies of that ABI would go unsearched while the check passed.
        foreach (var missing in expectedAbis.Where(a => !storeAbis.Contains(a)))
        {
            scan.Errors.Add($"no assembly store for {missing}, so its assemblies could not be searched.");
        }

        foreach (var extra in abis.Where(a => !expectedAbis.Contains(a)))
        {
            scan.Errors.Add($"native libraries for an unexpected ABI: {extra}.");
        }

        return scan;
    }

    /// <summary>
    /// Decodes one LZ4 block. Stops at the given output length or at the end of the input, whichever comes first, and
    /// throws <see cref="InvalidDataException"/> for a block that does not fit, so a broken block never loops or crashes.
    /// </summary>
    /// <returns>The decoded bytes and the offset just past the block.</returns>
    public static (byte[] Output, int End) DecodeLz4Block(byte[] source, int start, int outputLength)
    {
        if (outputLength < 0)
        {
            throw new InvalidDataException("negative output length");
        }

        var output = new byte[outputLength];
        var s = start;
        var d = 0;
        while (d < outputLength)
        {
            var token = Next(source, ref s);
            var literals = ReadLength(source, ref s, token >> 4);
            if (literals > source.Length - s || literals > outputLength - d)
            {
                throw new InvalidDataException("literals beyond the block");
            }

            Array.Copy(source, s, output, d, literals);
            s += literals;
            d += literals;
            if (d == outputLength)
            {
                break;
            }

            var offset = Next(source, ref s) | (Next(source, ref s) << 8);
            if (offset == 0 || offset > d)
            {
                throw new InvalidDataException("match offset outside the output");
            }

            var match = ReadLength(source, ref s, token & 15) + 4;
            if (match > outputLength - d)
            {
                throw new InvalidDataException("match beyond the block");
            }

            for (var i = 0; i < match; i++, d++)
            {
                output[d] = output[d - offset];
            }
        }

        return (output, s);
    }

    private static byte Next(byte[] source, ref int s)
    {
        if (s >= source.Length)
        {
            throw new InvalidDataException("the block ends early");
        }

        return source[s++];
    }

    private static int ReadLength(byte[] source, ref int s, int nibble)
    {
        var length = nibble;
        if (nibble == 15)
        {
            byte b;
            do
            {
                b = Next(source, ref s);
                length += b;
                if (length > int.MaxValue / 2)
                {
                    throw new InvalidDataException("length too large");
                }
            }
            while (b == 255);
        }

        return length;
    }

    /// <summary>
    /// Reads from the R8 report how much of the Java code is not obfuscated, optimized or shrunk, and fails the bundle
    /// if the share reached in any of them is below <see cref="MinimumR8Percentage"/>.
    /// </summary>
    private static void ReadR8Report(string name, byte[] content, ReleasePackageScan scan)
    {
        var stats = R8Stats.Match(Encoding.UTF8.GetString(content));
        scan.Obfuscated = R8Share(name, stats, "noObfuscationPercentage", "obfuscated", scan.Errors);
        scan.Optimized = R8Share(name, stats, "noOptimizationPercentage", "optimized", scan.Errors);
        scan.Shrunk = R8Share(name, stats, "noShrinkingPercentage", "shrunk", scan.Errors);
    }

    private static double? R8Share(string name, Match stats, string key, string what, List<string> errors)
    {
        var value = stats.Success
            ? Regex.Match(stats.Groups[1].Value, "\"" + key + "\"\\s*:\\s*(-?\\d+(?:\\.\\d+)?(?:[eE][+-]?\\d+)?)",
                RegexOptions.CultureInvariant)
            : Match.Empty;
        if (!value.Success
            || !double.TryParse(value.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var notReached)
            || notReached < 0 || notReached > 100)
        {
            errors.Add($"{name}: no readable stats.{key}, so how far R8 {what} the Java code is unknown.");
            return null;
        }

        var reached = 100 - notReached;
        if (reached < MinimumR8Percentage)
        {
            errors.Add($"{name}: R8 {what} {FormatPercentage(reached)} of the Java code, "
                + $"less than the {FormatPercentage(MinimumR8Percentage)} Google Play expects.");
        }

        return reached;
    }

    /// <summary>A share as Google Play shows it: rounded down to a whole percent.</summary>
    public static string FormatPercentage(double value) =>
        Math.Floor(value).ToString("0", CultureInfo.InvariantCulture) + " %";

    /// <summary>
    /// Compressed assemblies of .NET for Android: "XALZ", index, uncompressed size, then one LZ4 block. Only the store
    /// is read this way: the runtime that decompresses them names the magic itself.
    /// </summary>
    private static void SearchCompressedAssemblies(string name, byte[] content, List<(string Text, byte[] Bytes)> patterns,
        CommitIndex commits, ReleasePackageScan scan)
    {
        var at = IndexOf(content, CompressedAssemblyMagic, 0);
        if (at < 0)
        {
            scan.Errors.Add($"{name}: no compressed assembly found, so the assemblies could not be searched.");
        }

        while (at >= 0)
        {
            if (at + 12 > content.Length)
            {
                scan.Errors.Add($"{name}: a compressed assembly at {at} without a complete header.");
                return;
            }

            var size = BitConverter.ToInt32(content, at + 8);
            byte[] assembly;
            int end;
            try
            {
                (assembly, end) = DecodeLz4Block(content, at + 12, size);
            }
            catch (InvalidDataException e)
            {
                scan.Errors.Add($"{name}: the compressed assembly at {at} cannot be read ({e.Message}).");
                return;
            }

            if (assembly.Length < 2 || assembly[0] != (byte)'M' || assembly[1] != (byte)'Z')
            {
                scan.Errors.Add($"{name}: the compressed block at {at} is no assembly.");
            }

            scan.Assemblies++;
            Search($"{name} (assembly at {at})", assembly, patterns, commits, scan.Errors);
            at = IndexOf(content, CompressedAssemblyMagic, end);
        }
    }

    private static void Search(string where, byte[] content, List<(string Text, byte[] Bytes)> patterns, CommitIndex commits,
        List<string> errors)
    {
        foreach (var (text, bytes) in patterns)
        {
            var at = IndexOf(content, bytes, 0);
            if (at >= 0)
            {
                errors.Add($"{where}: contains \"{text.Replace("\0", "\\0")}\" at {at}.");
            }
        }

        foreach (var (commit, at) in commits.Find(content))
        {
            errors.Add($"{where}: contains the commit id {commit} at {at}.");
        }
    }

    /// <summary>"lib/arm64-v8a/x.so" (APK) or "base/lib/arm64-v8a/x.so" (bundle) gives "arm64-v8a".</summary>
    private static string? NativeLibraryAbi(string name)
    {
        if (!name.EndsWith(".so", StringComparison.Ordinal))
        {
            return null;
        }

        var parts = name.Split('/');
        var lib = Array.IndexOf(parts, "lib");
        return lib >= 0 && lib == parts.Length - 3 ? parts[lib + 1] : null;
    }

    private static bool IsSignatureFile(string name)
    {
        var parts = name.Split('/');
        return parts.Length >= 2
            && string.Equals(parts[parts.Length - 2], "META-INF", StringComparison.OrdinalIgnoreCase)
            && SignatureExtensions.Any(x => parts[parts.Length - 1].EndsWith(x, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Every loadable segment of a 64-bit ELF file must be aligned to at least 16 KB.</summary>
    private static void CheckElf(string name, byte[] elf, List<string> errors)
    {
        if (elf.Length < 64 || elf[0] != 0x7F || elf[1] != (byte)'E' || elf[2] != (byte)'L' || elf[3] != (byte)'F')
        {
            errors.Add($"{name}: not an ELF file.");
            return;
        }

        if (elf[4] != 2 || elf[5] != 1)
        {
            errors.Add($"{name}: not a 64-bit little-endian ELF file.");
            return;
        }

        var tableOffset = BitConverter.ToInt64(elf, 0x20);
        var entrySize = BitConverter.ToUInt16(elf, 0x36);
        var count = BitConverter.ToUInt16(elf, 0x38);
        if (entrySize < 56 || tableOffset < 64 || tableOffset + (long)entrySize * count > elf.Length)
        {
            errors.Add($"{name}: the program header table lies outside the file.");
            return;
        }

        var loads = 0;
        for (var i = 0; i < count; i++)
        {
            var header = (int)(tableOffset + (long)i * entrySize);
            if (BitConverter.ToUInt32(elf, header) != 1)
            {
                continue;
            }

            loads++;
            var align = BitConverter.ToInt64(elf, header + 0x30);
            if (align < PageAlignment || (align & (align - 1)) != 0)
            {
                errors.Add($"{name}: a LOAD segment is aligned to {align} bytes, 16 KB pages need {PageAlignment}.");
            }
        }

        if (loads == 0)
        {
            errors.Add($"{name}: no LOAD segment.");
        }
    }

    private static byte[] Gunzip(byte[] content, string name, List<string> errors)
    {
        try
        {
            using var gzip = new GZipStream(new MemoryStream(content), CompressionMode.Decompress);
            return ReadAll(gzip);
        }
        catch (InvalidDataException)
        {
            errors.Add($"{name}: cannot be decompressed.");
            return content;
        }
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    internal static int IndexOf(byte[] content, byte[] pattern, int start)
    {
        if (pattern.Length == 0)
        {
            return -1;
        }

        var last = content.Length - pattern.Length;
        for (var i = Math.Max(start, 0); i <= last; i++)
        {
            i = Array.IndexOf(content, pattern[0], i, last - i + 1);
            if (i < 0)
            {
                return -1;
            }

            var j = 1;
            while (j < pattern.Length && content[i + j] == pattern[j])
            {
                j++;
            }

            if (j == pattern.Length)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Finds commit ids of the repository: a run of exactly 40 hex digits that is a commit, or a shorter run of at least
    /// 7 after a "+" (the form of an informational version) that starts one. Commit ids of other projects, like the
    /// runtime's own, are not reported.
    /// </summary>
    private sealed class CommitIndex
    {
        private readonly HashSet<string> full;
        private readonly Dictionary<string, List<string>> byPrefix;

        public CommitIndex(IEnumerable<string> commits)
        {
            full = new HashSet<string>(commits.Select(c => c.Trim().ToLowerInvariant()).Where(c => c.Length == 40), StringComparer.Ordinal);
            byPrefix = full.GroupBy(c => c.Substring(0, 7), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        }

        public IEnumerable<(string Commit, int At)> Find(byte[] content)
        {
            if (full.Count == 0)
            {
                yield break;
            }

            var i = 0;
            while (i < content.Length)
            {
                if (!IsHex(content[i]))
                {
                    i++;
                    continue;
                }

                var start = i;
                while (i < content.Length && IsHex(content[i]))
                {
                    i++;
                }

                var length = i - start;
                if (length < 7 || length > 40)
                {
                    continue;
                }

                var run = Encoding.ASCII.GetString(content, start, length);
                if (length == 40 && full.Contains(run))
                {
                    yield return (run, start);
                }
                else if (start > 0 && content[start - 1] == (byte)'+'
                    && byPrefix.TryGetValue(run.Substring(0, 7), out var candidates)
                    && candidates.Any(c => c.StartsWith(run, StringComparison.Ordinal)))
                {
                    yield return (run, start);
                }
            }
        }

        private static bool IsHex(byte b) => (b >= (byte)'0' && b <= (byte)'9') || (b >= (byte)'a' && b <= (byte)'f');
    }
}

#if !RELEASE_PACKAGE_RULES_ONLY
/// <summary>The MSBuild task: checks a manifest and, if one is given, the bundle.</summary>
public sealed class CheckReleasePackage : Microsoft.Build.Utilities.Task
{
    /// <summary>The manifest as XML: the merged one, or what bundletool prints from the bundle.</summary>
    [Microsoft.Build.Framework.Required]
    public string ManifestFile { get; set; } = "";

    /// <summary>The bundle to check; empty to check the manifest only.</summary>
    public string PackageFile { get; set; } = "";

    [Microsoft.Build.Framework.Required]
    public string Package { get; set; } = "";

    [Microsoft.Build.Framework.Required]
    public string VersionName { get; set; } = "";

    [Microsoft.Build.Framework.Required]
    public string VersionCode { get; set; } = "";

    [Microsoft.Build.Framework.Required]
    public string MinSdk { get; set; } = "";

    [Microsoft.Build.Framework.Required]
    public string TargetSdk { get; set; } = "";

    public string[] AllowedPermissions { get; set; } = Array.Empty<string>();

    [Microsoft.Build.Framework.Required]
    public string ShareProvider { get; set; } = "";

    public string[] ExpectedAbis { get; set; } = Array.Empty<string>();

    public string[] ForbiddenTexts { get; set; } = Array.Empty<string>();

    /// <summary>A file with every commit id of the repository, one per line (git rev-list --all).</summary>
    public string CommitsFile { get; set; } = "";

    public override bool Execute()
    {
        var what = PackageFile.Length > 0 ? Path.GetFileName(PackageFile) : "merged manifest";
        var manifest = XDocument.Load(ManifestFile);
        var errors = ReleaseManifestRules.Check(manifest, new ReleaseManifestExpectations(
            Package, VersionName, VersionCode, MinSdk, TargetSdk, AllowedPermissions, ShareProvider));

        ReleasePackageScan? scan = null;
        if (PackageFile.Length > 0)
        {
            var commits = File.ReadAllLines(CommitsFile).Where(l => l.Trim().Length > 0).ToList();
            if (commits.Count == 0)
            {
                errors.Add("no commit ids to search for; the check needs the git history of the repository.");
            }

            using var package = File.OpenRead(PackageFile);
            scan = ReleasePackageRules.Check(package, ExpectedAbis, ForbiddenTexts, commits);
            errors.AddRange(scan.Errors);
        }

        foreach (var error in errors)
        {
            Log.LogError($"Release check ({what}): {error}");
        }

        if (errors.Count > 0)
        {
            return false;
        }

        Log.LogMessage(Microsoft.Build.Framework.MessageImportance.High,
            $"Release check passed ({what}): {string.Join(", ", ReleaseManifestRules.Permissions(manifest))}"
            + (scan is null ? "" : $"; {scan.Entries} entries, {scan.Assemblies} compressed assemblies, {scan.NativeLibraries} native libraries"
                + $"; R8: obfuscated {Share(scan.Obfuscated)}, optimized {Share(scan.Optimized)}, shrunk {Share(scan.Shrunk)}"));
        return true;
    }

    private static string Share(double? value) => value is null ? "?" : ReleasePackageRules.FormatPercentage(value.Value);
}
#endif
