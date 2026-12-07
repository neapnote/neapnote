using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.Components;

namespace Neapnote.Ui.Legal;

/// <summary>
/// The privacy policy, embedded as an XHTML fragment in German and English, written out as HTML for the page.
/// The writer knows only the few plain elements of the fragment and throws on anything else, so nothing from the
/// file reaches the page unchecked. On a phone a table does not fit, so every body cell after the first gets its
/// column name as a small label and the page shows each row as a card.
/// </summary>
public static class LegalText
{
    private static readonly HashSet<string> Elements = new(StringComparer.Ordinal)
    {
        "section", "h2", "h3", "p", "ul", "li", "strong", "table", "thead", "tbody", "tr", "th", "td",
    };

    private static readonly ConcurrentDictionary<string, MarkupString> Cache = new(StringComparer.Ordinal);

    /// <summary>The language of the text shown: German for German, English for every other language.</summary>
    public static string Language(CultureInfo culture) => culture.TwoLetterISOLanguageName == "de" ? "de" : "en";

    /// <summary>Whether the text exists in this language; otherwise the English one stands in.</summary>
    public static bool IsOwnLanguage(CultureInfo culture) => culture.TwoLetterISOLanguageName is "de" or "en";

    /// <summary>The privacy policy of a language (<c>de</c> or <c>en</c>) as HTML.</summary>
    public static MarkupString Privacy(string language) =>
        Cache.GetOrAdd(language, l => new MarkupString(Render(Load($"privacy.{l}.html"))));

    /// <summary>Writes a fragment as HTML. Throws <see cref="InvalidOperationException"/> on anything not allowed.</summary>
    public static string Render(string fragment)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader($"<root>{fragment}</root>"), settings);
        var root = XElement.Load(reader, LoadOptions.None);
        var html = new StringBuilder();
        foreach (var node in root.Nodes())
        {
            Write(node, html, labels: null);
        }

        return html.ToString();
    }

    private static string Load(string file)
    {
        var name = $"Neapnote.Ui.Legal.{file}";
        using var stream = typeof(LegalText).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"{name} is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static void Write(XNode node, StringBuilder html, IReadOnlyList<string>? labels)
    {
        switch (node)
        {
            case XText text:
                Encode(text.Value, html);
                break;
            case XElement element:
                WriteElement(element, html, labels);
                break;
            default:
                throw new InvalidOperationException($"A {node.NodeType} node is not allowed in a legal text.");
        }
    }

    private static void WriteElement(XElement element, StringBuilder html, IReadOnlyList<string>? labels)
    {
        var name = element.Name.LocalName;
        if (!Elements.Contains(name) || element.Name.NamespaceName.Length > 0)
        {
            throw new InvalidOperationException($"<{element.Name}> is not allowed in a legal text.");
        }

        html.Append('<').Append(name);
        foreach (var attribute in element.Attributes())
        {
            if (name == "h2" && attribute.Name.LocalName == "id")
            {
                html.Append(" id=\"");
                Encode(attribute.Value, html);
                html.Append('"');
            }
            else if (!(name == "tr" && attribute.Name.LocalName == "data-kinds"))
            {
                throw new InvalidOperationException($"<{name} {attribute.Name}> is not allowed in a legal text.");
            }
        }

        html.Append('>');
        if (name == "table")
        {
            labels = element.Element("thead")?.Descendants("th").Select(th => th.Value).ToList();
        }

        if (name == "tr" && element.Parent?.Name.LocalName == "tbody")
        {
            var index = 0;
            foreach (var child in element.Nodes())
            {
                if (child is XElement { Name.LocalName: "td" } cell)
                {
                    WriteCell(cell, index++, html, labels);
                }
                else
                {
                    Write(child, html, labels);
                }
            }
        }
        else
        {
            foreach (var child in element.Nodes())
            {
                Write(child, html, labels);
            }
        }

        html.Append("</").Append(name).Append('>');
    }

    private static void WriteCell(XElement cell, int index, StringBuilder html, IReadOnlyList<string>? labels)
    {
        if (cell.HasAttributes)
        {
            throw new InvalidOperationException("<td> takes no attributes in a legal text.");
        }

        html.Append("<td>");
        if (index > 0 && labels is not null && index < labels.Count)
        {
            html.Append("<span class=\"legal__label\">");
            Encode(labels[index], html);
            html.Append("</span>");
        }

        foreach (var child in cell.Nodes())
        {
            Write(child, html, labels);
        }

        html.Append("</td>");
    }

    private static void Encode(string text, StringBuilder html)
    {
        foreach (var c in text)
        {
            _ = c switch
            {
                '&' => html.Append("&amp;"),
                '<' => html.Append("&lt;"),
                '>' => html.Append("&gt;"),
                '"' => html.Append("&quot;"),
                _ => html.Append(c),
            };
        }
    }
}
