using System.Collections.Concurrent;
using System.Text;

namespace Neapnote.Ui.Legal;

/// <summary>A run of text in a notices file; <see cref="IsCode"/> marks text written in backticks.</summary>
public sealed record NoticeInline(string Text, bool IsCode);

/// <summary>One block of a section in a notices file.</summary>
public abstract record NoticeBlock;

/// <summary>A paragraph; its lines are joined with spaces.</summary>
public sealed record NoticeParagraph(IReadOnlyList<NoticeInline> Inlines) : NoticeBlock;

/// <summary>A third-level heading inside a section.</summary>
public sealed record NoticeHeading(string Text) : NoticeBlock;

/// <summary>A preformatted block, written as a <c>text</c> code fence.</summary>
public sealed record NoticeCode(string Text) : NoticeBlock;

/// <summary>A table; every row has as many cells as the header.</summary>
public sealed record NoticeTable(IReadOnlyList<string> Header, IReadOnlyList<IReadOnlyList<IReadOnlyList<NoticeInline>>> Rows)
    : NoticeBlock
{
    /// <summary>The column with this header, or -1.</summary>
    public int Column(string header) => Header.ToList().IndexOf(header);
}

/// <summary>A second-level section of a notices file.</summary>
public sealed record NoticeSection(string Title, IReadOnlyList<NoticeBlock> Blocks)
{
    /// <summary>The first table of the section, if any.</summary>
    public NoticeTable? Table => Blocks.OfType<NoticeTable>().FirstOrDefault();
}

/// <summary>A notices file: the title and its sections. Text before the first section is not kept.</summary>
public sealed record NoticeDocument(string Title, IReadOnlyList<NoticeSection> Sections)
{
    /// <summary>The section with this title, or null.</summary>
    public NoticeSection? Section(string title) => Sections.FirstOrDefault(s => s.Title == title);
}

/// <summary>
/// The third-party notices of the app: <c>THIRD_PARTY_NOTICES.md</c>, the notices of the components and the licence of
/// the app, all embedded. The reader knows only the little Markdown that file uses (headings, paragraphs, tables, text
/// fences, backticks) and throws on anything else, so nothing from the file reaches the page unchecked; the page
/// writes every piece as text, never as markup.
/// </summary>
public static class ThirdPartyNotices
{
    /// <summary>The name under which the licence of the app itself is shown.</summary>
    public const string AppLicense = "neapnote";

    private const string Prefix = "Neapnote.Ui.Legal.";
    private static readonly Lazy<NoticeDocument> LazyDocument = new(() => Read(Load("THIRD_PARTY_NOTICES.md")));
    private static readonly ConcurrentDictionary<string, string> Texts = new(StringComparer.Ordinal);
    private static readonly Lazy<IReadOnlyList<(string Name, string Title)>> LazyNotices = new(ReadNotices);

    /// <summary>The embedded <c>THIRD_PARTY_NOTICES.md</c>.</summary>
    public static NoticeDocument Document => LazyDocument.Value;

    /// <summary>The notices named in the section "Notices": name and title, in file order.</summary>
    public static IReadOnlyList<(string Name, string Title)> Notices => LazyNotices.Value;

    private static IReadOnlyList<(string Name, string Title)> ReadNotices()
    {
        var table = Document.Section("Notices")?.Table
            ?? throw new InvalidOperationException("The notices file has no table of notices.");
        int name = table.Column("Notice"), title = table.Column("Title");
        return table.Rows.Select(r => (Plain(r[name]), Plain(r[title]))).ToList();
    }

    /// <summary>
    /// The text of a notice, or of the licence of the app for <see cref="AppLicense"/>, reflowed for a narrow screen;
    /// null for any other name. Only names from the table of notices are looked up.
    /// </summary>
    public static string? Text(string name)
    {
        string resource;
        if (name == AppLicense)
        {
            resource = "LICENSE";
        }
        else if (Notices.Any(n => n.Name == name))
        {
            resource = $"notices.{name}.txt";
        }
        else
        {
            return null;
        }

        return Texts.GetOrAdd(resource, r => Reflow(Load(r)));
    }

    /// <summary>Joins the inlines of a cell as plain text.</summary>
    public static string Plain(IReadOnlyList<NoticeInline> inlines) => string.Concat(inlines.Select(i => i.Text));

    /// <summary>
    /// Joins the lines of each paragraph of a hard-wrapped text, so it wraps to the width of the screen. A line is
    /// joined to the one before only when that one is long enough to have been wrapped (<see cref="WrappedLength"/>
    /// characters or more); so headings, addresses and short lines keep their own line. Blank lines, lines of rule
    /// characters only (<c>-=#*_</c>) and lines that start a numbered or bulleted item stay as they are. The words are
    /// not changed.
    /// </summary>
    public static string Reflow(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var result = new StringBuilder(text.Length);
        var previous = (string?)null;
        foreach (var line in lines)
        {
            var join = previous is not null && previous.TrimEnd().Length >= WrappedLength && line.Trim().Length > 0
                && !IsRule(line) && !IsRule(previous) && !StartsItem(line.TrimStart());
            if (previous is not null)
            {
                result.Append(join ? ' ' : '\n');
            }

            result.Append(join ? line.TrimStart() : line);
            previous = line;
        }

        return result.ToString();
    }

    /// <summary>The length from which a line counts as wrapped: the texts wrap at about 70 to 80 characters.</summary>
    public const int WrappedLength = 60;

    /// <summary>Reads a notices file. Throws <see cref="FormatException"/> on anything the file is not meant to hold.</summary>
    public static NoticeDocument Read(string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        string? title = null;
        var sections = new List<NoticeSection>();
        List<NoticeBlock>? blocks = null;
        string? sectionTitle = null;
        var paragraph = new List<string>();

        void EndParagraph(int line)
        {
            if (paragraph.Count > 0)
            {
                blocks?.Add(new NoticeParagraph(Inlines(string.Join(' ', paragraph), line)));
                paragraph.Clear();
            }
        }

        void EndSection()
        {
            if (sectionTitle is not null)
            {
                sections.Add(new NoticeSection(sectionTitle, blocks!));
            }
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var number = i + 1;
            if (line.Length == 0)
            {
                EndParagraph(number);
            }
            else if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                if (title is not null || sectionTitle is not null)
                {
                    throw Error(number, "a second title");
                }

                title = line[2..].Trim();
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                EndParagraph(number);
                EndSection();
                sectionTitle = line[3..].Trim();
                blocks = [];
            }
            else if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                EndParagraph(number);
                Section(blocks, number).Add(new NoticeHeading(line[4..].Trim()));
            }
            else if (line.StartsWith("```", StringComparison.Ordinal))
            {
                EndParagraph(number);
                if (line != "```text")
                {
                    throw Error(number, "a code fence that is not ```text");
                }

                var code = new List<string>();
                for (i++; i < lines.Length && lines[i] != "```"; i++)
                {
                    code.Add(lines[i]);
                }

                if (i == lines.Length)
                {
                    throw Error(number, "a code fence without its end");
                }

                Section(blocks, number).Add(new NoticeCode(string.Join('\n', code)));
            }
            else if (line.StartsWith('|'))
            {
                EndParagraph(number);
                var start = i;
                while (i + 1 < lines.Length && lines[i + 1].StartsWith('|'))
                {
                    i++;
                }

                Section(blocks, number).Add(Table(lines[start..(i + 1)], start + 1));
            }
            else if (line[0] is '#' or '-' or '+' or '*' or '>' or ' ' or '\t' || IsNumbered(line))
            {
                throw Error(number, "a construct the reader does not know");
            }
            else
            {
                paragraph.Add(line);
            }
        }

        EndParagraph(lines.Length);
        EndSection();
        return new NoticeDocument(title ?? throw Error(1, "no title"), sections);
    }

    private static List<NoticeBlock> Section(List<NoticeBlock>? blocks, int line) =>
        blocks ?? throw Error(line, "a block before the first section");

    private static NoticeTable Table(string[] lines, int firstLine)
    {
        if (lines.Length < 2 || Cells(lines[1]).Any(c => c.Trim('-', ':', ' ').Length > 0 || !c.Contains('-')))
        {
            throw Error(firstLine, "a table without a separator row");
        }

        var header = Cells(lines[0]).Select(c => c.Trim()).ToList();
        var rows = new List<IReadOnlyList<IReadOnlyList<NoticeInline>>>();
        for (var r = 2; r < lines.Length; r++)
        {
            var cells = Cells(lines[r]);
            if (cells.Count != header.Count)
            {
                throw Error(firstLine + r, $"a row with {cells.Count} cells instead of {header.Count}");
            }

            rows.Add(cells.Select(c => (IReadOnlyList<NoticeInline>)Inlines(c.Trim(), firstLine + r)).ToList());
        }

        return new NoticeTable(header, rows);
    }

    private static List<string> Cells(string line)
    {
        if (!line.EndsWith('|') || line.Length < 2)
        {
            throw new FormatException("A table row must start and end with |.");
        }

        return line[1..^1].Split('|').ToList();
    }

    private static List<NoticeInline> Inlines(string text, int line)
    {
        var parts = text.Split('`');
        if (parts.Length % 2 == 0)
        {
            throw Error(line, "an unclosed backtick");
        }

        var inlines = new List<NoticeInline>();
        for (var p = 0; p < parts.Length; p++)
        {
            var isCode = p % 2 == 1;
            if (!isCode && parts[p].IndexOfAny(['*', '_', '[', ']', '<', '>', '\\']) >= 0)
            {
                throw Error(line, "Markdown or HTML outside backticks");
            }

            if (parts[p].Length > 0)
            {
                inlines.Add(new NoticeInline(parts[p], isCode));
            }
        }

        return inlines;
    }

    private static bool IsNumbered(string line)
    {
        var digits = 0;
        while (digits < line.Length && char.IsAsciiDigit(line[digits]))
        {
            digits++;
        }

        return digits > 0 && digits + 1 < line.Length && line[digits] is '.' or ')' && line[digits + 1] == ' ';
    }

    private static bool StartsItem(string line)
    {
        if (line.Length > 1 && line[0] is '-' or '*' or '•' && line[1] == ' ')
        {
            return true;
        }

        return IsNumbered(line);
    }

    private static bool IsRule(string line) => line.Trim().Length > 0 && line.Trim().All(c => c is '-' or '=' or '#' or '*' or '_');

    private static FormatException Error(int line, string what) => new($"Line {line} of the notices file holds {what}.");

    private static string Load(string name)
    {
        using var stream = typeof(ThirdPartyNotices).Assembly.GetManifestResourceStream(Prefix + name)
            ?? throw new InvalidOperationException($"{Prefix}{name} is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
