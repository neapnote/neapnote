using System.Text.RegularExpressions;

namespace Neapnote.Core.Tests;

/// <summary>
/// The code is public: comments and texts in it are English and do not point at project phases, plans, drafts or
/// decisions that are not published. The reason belongs in the sentence itself. This file is the only exception,
/// because it has to name what it looks for.
/// </summary>
public partial class PublicCommentTests
{
    private const string ThisFile = "PublicCommentTests.cs";

    [Fact]
    public void Files_do_not_reference_phases_or_drafts()
    {
        var files = PublicSourceFiles.Scan().ToList();
        Assert.Contains(files, file => file.Relative == "src/Neapnote.App/Neapnote.App.csproj");
        Assert.Contains(files, file => file.Relative == "Neapnote.slnx");

        var hits = PublicSourceFiles.Hits(path => Path.GetFileName(path) != ThisFile, InternalReference);

        Assert.True(hits.Count == 0, string.Join(Environment.NewLine, hits));
    }

    [Fact]
    public void Comments_are_english()
    {
        var hits = PublicSourceFiles.Hits(path => PublicSourceFiles.IsCode(path) && Path.GetFileName(path) != ThisFile,
            line => HasUmlautOutsideQuotes(line) ? "German" : null);

        Assert.True(hits.Count == 0, string.Join(Environment.NewLine, hits));
    }

    [Theory]
    [InlineData("/// Off by default (see ARCHITECTURE).")]
    [InlineData("/// missing in files written before Phase 10.")]
    [InlineData("// the limits agreed for phase 11")]
    [InlineData("// (device test 2026-11-15)")]
    [InlineData("// Device test 4: switched on")]
    [InlineData("/// The fixed list (plan 12c).")]
    [InlineData("/* Two groups (draft shots-12c/) */")]
    [InlineData("@* As in the approved draft: *@")]
    [InlineData("/// (decision 2026-11-09)")]
    [InlineData("/// (decision 11c B)")]
    [InlineData("/// (decision feedback 1)")]
    [InlineData("/// Keys of hidden features (11c B).")]
    [InlineData("/// The export (12c).")]
    public void Finds_internal_references(string line) => Assert.NotNull(InternalReference(line));

    [Theory]
    [InlineData("/// The crash review on the analysis page.")]
    [InlineData("<data name=\"Cycle_Phase\" xml:space=\"preserve\">")]
    [InlineData("/* Onboarding step 2: a calm lead. */")]
    [InlineData("/// Health Connect storage (block 6xxx).")]
    [InlineData("// Seen on the test device: 7 s frozen.")]
    [InlineData("var hash = Convert.FromHexString(\"12c4\");")]
    public void Leaves_ordinary_lines_alone(string line) => Assert.Null(InternalReference(line));

    [Theory]
    [InlineData("/// Die Analyse läuft im Hintergrund.", true)]
    [InlineData("// Größe der Seite", true)]
    [InlineData("/// <summary>\"Hide sleep quality\" / \"Schlafqualität ausblenden\".</summary>", false)]
    [InlineData("/// the German label begins with the name (\"Stärkstes Symptom", false)]
    [InlineData("// never „Auslöser“", false)]
    [InlineData("Assert.Equal(\"Übersicht\", heading);", false)]
    [InlineData("var separator = 'ß';", false)]
    [InlineData("[\"tags\"] = \"\"\"[{\"label\":\"Kribbeln in den Händen\"}]\"\"\",", false)]
    [InlineData("// don't change it, it's fixed", false)]
    public void Recognises_german_outside_quotes(string line, bool expected) =>
        Assert.Equal(expected, HasUmlautOutsideQuotes(line));

    [Fact]
    public void Doc_comments_have_no_leftovers_of_removed_text()
    {
        var hits = new List<string>();
        foreach (var (path, relative) in PublicSourceFiles.Scan().Where(f => Path.GetExtension(f.Path) == ".cs"))
        {
            var lines = File.ReadAllLines(path);
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (DocLineStartingWithPunctuation().IsMatch(line))
                {
                    hits.Add($"{relative}:{i + 1}: a doc line starts with a punctuation mark");
                }

                if (line == "/// <summary>" && i > 0
                    && lines[i - 1].TrimEnd().EndsWith("</summary>", StringComparison.Ordinal))
                {
                    hits.Add($"{relative}:{i + 1}: a second summary");
                }
            }
        }

        Assert.True(hits.Count == 0, string.Join(Environment.NewLine, hits));
    }

    [GeneratedRegex(@"^///\s*[.,;:]")]
    private static partial Regex DocLineStartingWithPunctuation();

    internal static string? InternalReference(string line)
    {
        var match = InternalReferencePattern().Match(line);
        return match.Success ? match.Value : null;
    }

    internal static bool HasUmlautOutsideQuotes(string line) =>
        UmlautPattern().IsMatch(QuotePattern().Replace(line, string.Empty));

    [GeneratedRegex(
        @"ARCHITECTURE|\b[Pp]hase \d|\b[Dd]evice test|\bplan \d|shots-|approved draft" +
        @"|\bdecision (\d|[Pp]hase|feedback)|\(\d{1,2}[a-d]( [A-Z])?\)")]
    private static partial Regex InternalReferencePattern();

    /// <summary>
    /// A raw string """…""", "…" and „…“ (an open quote runs to the end of the line, for quotes that wrap) and a
    /// char literal 'x'.
    /// </summary>
    [GeneratedRegex("\"{3}.*?(\"{3}|$)|\"[^\"]*(\"|$)|„[^“]*(“|$)|'.'")]
    private static partial Regex QuotePattern();

    [GeneratedRegex("[äöüÄÖÜß]")]
    private static partial Regex UmlautPattern();
}
