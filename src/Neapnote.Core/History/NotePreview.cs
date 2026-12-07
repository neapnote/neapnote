using System.Globalization;
using System.Text;

namespace Neapnote.Core.History;

/// <summary>The beginning of a note for the day ruler of the history: one line, short, never split inside a character.</summary>
public static class NotePreview
{
    /// <summary>Characters (text elements, so an emoji counts as one) shown before the text is cut.</summary>
    public const int MaxLength = 40;

    public const string Ellipsis = "…";

    /// <summary>
    /// Line breaks and runs of white space become one space; a longer text is cut after <see cref="MaxLength"/>
    /// characters, at the last space when there is one in the second half, and ends with <see cref="Ellipsis"/>.
    /// Returns <c>null</c> for a text without content.
    /// </summary>
    public static string? Of(string? text, int maxLength = MaxLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 1);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var line = Collapse(text);
        var elements = StringInfo.ParseCombiningCharacters(line);
        if (elements.Length <= maxLength)
        {
            return line;
        }

        var cut = line[..elements[maxLength]];
        var space = cut.LastIndexOf(' ');
        if (space > cut.Length / 2)
        {
            cut = cut[..space];
        }

        return cut.TrimEnd() + Ellipsis;
    }

    private static string Collapse(string text)
    {
        var builder = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var c in text.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = true;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(c);
        }

        return builder.ToString();
    }
}
