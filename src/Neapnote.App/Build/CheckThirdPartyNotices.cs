#nullable enable
// Checks THIRD_PARTY_NOTICES.md against the packages a Release build ships. Compiled by RoslynCodeTaskFactory for the
// build and, without the task class, into the tests, so the rules can be tried with wrong examples.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

/// <summary>What the check knows of one shipped package.</summary>
public sealed class ShippedPackage
{
    public ShippedPackage(string id, string version, string? licenseExpression, string? licenseFileText, IReadOnlyList<string> notices)
    {
        Id = id;
        Version = version;
        LicenseExpression = licenseExpression;
        LicenseFileText = licenseFileText;
        Notices = notices;
    }

    public string Id { get; }

    public string Version { get; }

    /// <summary>The SPDX expression of the nuspec, if it declares one.</summary>
    public string? LicenseExpression { get; }

    /// <summary>The text of the licence file the nuspec names instead of an expression.</summary>
    public string? LicenseFileText { get; }

    /// <summary>The texts of the notice files in the package.</summary>
    public IReadOnlyList<string> Notices { get; }

    /// <summary>Reads a package folder: its nuspec and every file with "notice" in its name.</summary>
    public static ShippedPackage FromDirectory(string id, string version, string directory)
    {
        string? expression = null;
        string? licenseFile = null;
        var nuspec = Directory.Exists(directory) ? Directory.GetFiles(directory, "*.nuspec").FirstOrDefault() : null;
        if (nuspec is not null)
        {
            var license = XDocument.Load(nuspec).Descendants().FirstOrDefault(e => e.Name.LocalName == "license");
            if (license is not null && (string?)license.Attribute("type") == "expression")
            {
                expression = license.Value.Trim();
            }
            else if (license is not null && (string?)license.Attribute("type") == "file")
            {
                var path = Path.Combine(directory, license.Value.Trim());
                licenseFile = File.Exists(path) ? File.ReadAllText(path) : null;
            }
        }

        var notices = Directory.Exists(directory)
            ? Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
                .Where(f => Path.GetFileName(f).IndexOf("notice", StringComparison.OrdinalIgnoreCase) >= 0)
                .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".txt" or ".md" or "")
                .OrderBy(f => f, StringComparer.Ordinal)
                .Select(File.ReadAllText)
                .ToList()
            : new List<string>();
        return new ShippedPackage(id, version, expression, licenseFile, notices);
    }
}

/// <summary>What the check found: problems that always fail the build, and versions that differ from their row.</summary>
public sealed class ThirdPartyNoticesResult
{
    public ThirdPartyNoticesResult(IReadOnlyList<string> errors, IReadOnlyList<string> versionMismatches)
    {
        Errors = errors;
        VersionMismatches = versionMismatches;
    }

    /// <summary>One sentence per problem; empty when the file fits the packages.</summary>
    public IReadOnlyList<string> Errors { get; }

    /// <summary>
    /// One sentence per package whose version is not in its row. Another SDK or workload patch changes these versions
    /// without a change in the repository, so only the store bundle treats them as errors.
    /// </summary>
    public IReadOnlyList<string> VersionMismatches { get; }
}

/// <summary>The rules of the check, without MSBuild.</summary>
public static class ThirdPartyNoticesRules
{
    /// <summary>
    /// Every problem found, one sentence each. <paramref name="storedNotices"/>
    /// maps the file names under third_party/notices (without .txt) to their text, <paramref name="knownLicenseFiles"/>
    /// the SHA-256 of a normalised licence file to its SPDX expression.
    /// </summary>
    public static ThirdPartyNoticesResult Check(
        string markdown,
        IReadOnlyDictionary<string, string> storedNotices,
        IReadOnlyList<ShippedPackage> packages,
        IReadOnlyDictionary<string, string> knownLicenseFiles)
    {
        var errors = new List<string>();
        var mismatches = new List<string>();
        var rows = PackageRows(markdown, errors);
        var noticeNames = Table(markdown, "Notices", errors).Select(r => r.Count > 0 ? Plain(r[0]) : "").ToList();
        var used = new HashSet<string>(StringComparer.Ordinal);
        var usedNotices = new HashSet<string>(StringComparer.Ordinal);

        foreach (var name in noticeNames.Where(n => !storedNotices.ContainsKey(n)))
        {
            errors.Add($"The notice {name} is listed, but third_party/notices/{name}.txt does not exist.");
        }

        foreach (var name in storedNotices.Keys.Where(n => !noticeNames.Contains(n)))
        {
            errors.Add($"third_party/notices/{name}.txt is not in the table of notices.");
        }

        var normalisedNotices = storedNotices.ToDictionary(n => n.Key, n => Normalise(n.Value, dropHeadings: true));
        foreach (var package in packages)
        {
            var row = Match(package.Id, rows, errors);
            if (row is null)
            {
                continue;
            }

            used.Add(row.MatchedToken!);
            row.MatchedToken = null;
            var label = $"{package.Id} {package.Version}";
            if (row.Versions is { } versions && !versions.Contains(package.Version))
            {
                mismatches.Add($"{label}: the version is not in its row ({string.Join(", ", versions)}).");
            }

            var license = package.LicenseExpression
                ?? (package.LicenseFileText is { } text && knownLicenseFiles.TryGetValue(Hash(text), out var known) ? known : null);
            if (license is null)
            {
                errors.Add($"{label}: its licence is neither an SPDX expression nor a known licence file.");
            }
            else if (license != row.License)
            {
                errors.Add($"{label}: the package declares {license}, its row says {row.License}.");
            }

            foreach (var notice in package.Notices)
            {
                var normalised = Normalise(notice, dropHeadings: true);
                var stored = normalisedNotices.FirstOrDefault(n => n.Value == normalised).Key;
                if (stored is null)
                {
                    errors.Add($"{label}: it carries a notice that is not under third_party/notices.");
                }
                else if (!row.Notices.Contains(stored))
                {
                    errors.Add($"{label}: it carries the notice {stored}, its row names {(row.Notices.Count == 0 ? "none" : string.Join(", ", row.Notices))}.");
                }
                else
                {
                    usedNotices.Add(stored);
                }
            }
        }

        foreach (var token in rows.SelectMany(r => r.Tokens).Where(t => !used.Contains(t)))
        {
            errors.Add($"The row entry {token} matches no shipped package.");
        }

        foreach (var name in noticeNames.Where(n => storedNotices.ContainsKey(n) && !usedNotices.Contains(n)))
        {
            errors.Add($"The notice {name} belongs to no shipped package.");
        }

        return new ThirdPartyNoticesResult(errors, mismatches);
    }

    /// <summary>Line endings as LF, no trailing spaces, no blank lines at the ends; optionally without lines that
    /// start with '#', which only frame the notices of the bindings and name their licence in varying words.</summary>
    public static string Normalise(string text, bool dropHeadings)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd())
            .Where(l => !dropHeadings || !l.StartsWith("#", StringComparison.Ordinal));
        return string.Join("\n", lines).Trim('\n');
    }

    public static string Hash(string text)
    {
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(Normalise(text, dropHeadings: false)));
        return string.Concat(bytes.Select(b => b.ToString("x2")));
    }

    private sealed class Row
    {
        public List<string> Tokens { get; } = new List<string>();

        public HashSet<string>? Versions { get; set; }

        public string License { get; set; } = "";

        public HashSet<string> Notices { get; set; } = new HashSet<string>(StringComparer.Ordinal);

        public string? MatchedToken { get; set; }
    }

    private static Row? Match(string id, List<Row> rows, List<string> errors)
    {
        var exact = rows.Where(r => r.Tokens.Contains(id)).ToList();
        if (exact.Count > 0)
        {
            exact[0].MatchedToken = id;
            if (exact.Count > 1)
            {
                errors.Add($"{id} stands in more than one row.");
            }

            return exact[0];
        }

        var families = rows
            .SelectMany(r => r.Tokens.Where(t => t.EndsWith(".*", StringComparison.Ordinal)
                && id.StartsWith(t.Substring(0, t.Length - 1), StringComparison.Ordinal)).Select(t => (Row: r, Token: t)))
            .OrderByDescending(m => m.Token.Length)
            .ToList();
        if (families.Count == 0)
        {
            errors.Add($"{id} is shipped but matches no row of THIRD_PARTY_NOTICES.md.");
            return null;
        }

        if (families.Count > 1 && families[1].Token.Length == families[0].Token.Length)
        {
            errors.Add($"{id} matches {families[0].Token} and {families[1].Token} equally.");
        }

        families[0].Row.MatchedToken = families[0].Token;
        return families[0].Row;
    }

    private static List<Row> PackageRows(string markdown, List<string> errors)
    {
        var table = Table(markdown, "Packages", errors, out var header);
        int version = header.IndexOf("Version"), license = header.IndexOf("License"), notice = header.IndexOf("Notice");
        if (version < 0 || license < 0 || notice < 0)
        {
            errors.Add("The table of packages needs the columns Version, License and Notice.");
            return new List<Row>();
        }

        var rows = new List<Row>();
        foreach (var cells in table.Where(c => c[0].TrimStart().StartsWith("`", StringComparison.Ordinal)))
        {
            var row = new Row { License = Plain(cells[license]) };
            var parts = cells[0].Split('`');
            for (var i = 1; i < parts.Length; i += 2)
            {
                row.Tokens.Add(parts[i]);
            }

            var v = Plain(cells[version]);
            if (v != "see build")
            {
                row.Versions = new HashSet<string>(v.Split(',').Select(x => x.Trim()), StringComparer.Ordinal);
            }

            var n = Plain(cells[notice]);
            if (n != "–")
            {
                row.Notices = new HashSet<string>(n.Split(',').Select(x => x.Trim()), StringComparer.Ordinal);
            }

            rows.Add(row);
        }

        return rows;
    }

    private static List<List<string>> Table(string markdown, string section, List<string> errors) =>
        Table(markdown, section, errors, out _);

    private static List<List<string>> Table(string markdown, string section, List<string> errors, out List<string> header)
    {
        header = new List<string>();
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var start = Array.IndexOf(lines, "## " + section);
        if (start < 0)
        {
            errors.Add($"THIRD_PARTY_NOTICES.md has no section {section}.");
            return new List<List<string>>();
        }

        var table = lines.Skip(start + 1).TakeWhile(l => !l.StartsWith("## ", StringComparison.Ordinal))
            .SkipWhile(l => !l.StartsWith("|", StringComparison.Ordinal))
            .TakeWhile(l => l.StartsWith("|", StringComparison.Ordinal))
            .Select(l => l.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToList())
            .ToList();
        if (table.Count < 2)
        {
            errors.Add($"The section {section} has no table.");
            return new List<List<string>>();
        }

        header = table[0];
        return table.Skip(2).ToList();
    }

    private static string Plain(string cell) => cell.Replace("`", "").Trim();
}

#if !THIRD_PARTY_NOTICES_RULES_ONLY
/// <summary>
/// The MSBuild task: reads the packages of the build and reports every problem as a build error, a differing version
/// only as a warning unless <see cref="StrictVersions"/> is set.
/// </summary>
public sealed class CheckThirdPartyNotices : Microsoft.Build.Utilities.Task
{
    /// <summary>THIRD_PARTY_NOTICES.md.</summary>
    [Microsoft.Build.Framework.Required]
    public string NoticesFile { get; set; } = "";

    /// <summary>third_party/notices.</summary>
    [Microsoft.Build.Framework.Required]
    public string NoticesDirectory { get; set; } = "";

    /// <summary>The shipped packages as "id|version|folder"; without a folder, the package lies under <see cref="PackageRoot"/>.</summary>
    [Microsoft.Build.Framework.Required]
    public string[] Packages { get; set; } = Array.Empty<string>();

    /// <summary>The NuGet package folder, where packages lie as lowercase id/version.</summary>
    [Microsoft.Build.Framework.Required]
    public string PackageRoot { get; set; } = "";

    /// <summary>Known licence files as "sha256|SPDX expression".</summary>
    public string[] KnownLicenseFiles { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Whether a version that differs from its row fails the build (the store bundle) or only warns (every other
    /// Release build).
    /// </summary>
    public bool StrictVersions { get; set; }

    /// <summary>Written when the check passes, so the outer build can tell it ran.</summary>
    [Microsoft.Build.Framework.Required]
    public string StampFile { get; set; } = "";

    public override bool Execute()
    {
        var stored = Directory.GetFiles(NoticesDirectory, "*.txt")
            .ToDictionary(f => Path.GetFileNameWithoutExtension(f), File.ReadAllText, StringComparer.Ordinal);
        var known = KnownLicenseFiles.Select(k => k.Split('|')).ToDictionary(k => k[0], k => k[1], StringComparer.Ordinal);
        var packages = Packages.Distinct(StringComparer.Ordinal).Select(p => p.Split('|'))
            .Select(p => ShippedPackage.FromDirectory(p[0], p[1],
                p[2].Length > 0 ? p[2] : Path.Combine(PackageRoot, p[0].ToLowerInvariant(), p[1].ToLowerInvariant())))
            .ToList();
        var result = ThirdPartyNoticesRules.Check(File.ReadAllText(NoticesFile), stored, packages, known);
        foreach (var error in result.Errors)
        {
            Log.LogError("Third-party notices: " + error);
        }

        foreach (var mismatch in result.VersionMismatches)
        {
            if (StrictVersions)
            {
                Log.LogError("Third-party notices: " + mismatch);
            }
            else
            {
                Log.LogWarning("Third-party notices: " + mismatch + " Update THIRD_PARTY_NOTICES.md before a store build.");
            }
        }

        if (result.Errors.Count > 0 || (StrictVersions && result.VersionMismatches.Count > 0))
        {
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(StampFile)!);
        File.WriteAllText(StampFile, packages.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Log.LogMessage(Microsoft.Build.Framework.MessageImportance.High,
            $"Third-party notices check passed for {Path.GetFileNameWithoutExtension(StampFile)}: {packages.Count} packages and runtime packs.");
        return true;
    }
}
#endif
