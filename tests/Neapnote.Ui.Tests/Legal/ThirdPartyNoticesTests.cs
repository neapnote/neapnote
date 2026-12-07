using Neapnote.Ui.Legal;

namespace Neapnote.Ui.Tests.Legal;

/// <summary>
/// The reader of THIRD_PARTY_NOTICES.md on fixed examples, the reflowing of long texts, and the embedded file itself:
/// it reads, every licence it names has its text, every notice it names is embedded.
/// </summary>
public class ThirdPartyNoticesTests
{
    [Fact]
    public void Reads_headings_paragraphs_tables_and_text_fences()
    {
        var document = ThirdPartyNotices.Read("""
            # Title

            Intro, not kept.

            ## Packages

            A paragraph
            on two lines with `code`.

            | Package | License |
            |---------|---------|
            | `A.B`, `C.*` | MIT |

            ### MIT

            ```text
              indented
            <b>kept as text</b>
            ```
            """);

        Assert.Equal("Title", document.Title);
        var section = Assert.Single(document.Sections);
        Assert.Equal("Packages", section.Title);
        Assert.Collection(section.Blocks,
            b => Assert.Equal(
                [new NoticeInline("A paragraph on two lines with ", false), new NoticeInline("code", true), new NoticeInline(".", false)],
                Assert.IsType<NoticeParagraph>(b).Inlines),
            b =>
            {
                var table = Assert.IsType<NoticeTable>(b);
                Assert.Equal(["Package", "License"], table.Header);
                var row = Assert.Single(table.Rows);
                Assert.Equal(
                    [new NoticeInline("A.B", true), new NoticeInline(", ", false), new NoticeInline("C.*", true)], row[0]);
                Assert.Equal("MIT", ThirdPartyNotices.Plain(row[1]));
                Assert.Equal(1, table.Column("License"));
            },
            b => Assert.Equal("MIT", Assert.IsType<NoticeHeading>(b).Text),
            b => Assert.Equal("  indented\n<b>kept as text</b>", Assert.IsType<NoticeCode>(b).Text));
    }

    [Theory]
    [InlineData("A [link](https://example.org).")]
    [InlineData("Some <b>HTML</b>.")]
    [InlineData("An *emphasis*.")]
    [InlineData("An `unclosed backtick.")]
    [InlineData("- a list item")]
    [InlineData("1. a numbered item")]
    [InlineData("> a quote")]
    [InlineData("```\nplain fence\n```")]
    [InlineData("```text\nno end")]
    [InlineData("| A | B |\n|---|---|\n| one cell |")]
    [InlineData("| A | B |\n| no | separator |")]
    [InlineData("#### deep heading")]
    public void Throws_on_anything_the_file_is_not_meant_to_hold(string block)
    {
        Assert.Throws<FormatException>(() => ThirdPartyNotices.Read($"# Title\n\n## Section\n\n{block}\n"));
    }

    [Fact]
    public void Throws_on_a_block_before_the_first_section()
    {
        Assert.Throws<FormatException>(() => ThirdPartyNotices.Read("# Title\n\n| A |\n|---|\n| x |\n"));
    }

    [Fact]
    public void Reflow_joins_wrapped_lines_and_keeps_short_ones_rules_and_items()
    {
        const string text = """
                              CENTERED HEADING
                          Version 1

            Permission is hereby granted, free of charge, to any person obtaining
            a copy of this software.
            ------------------------------
            1.  first item that is long enough to have been wrapped by its author
            2.  second item
                  "Term" shall mean the terms and conditions for use, reproduction,
                  and distribution.
            """;

        Assert.Equal("""
                              CENTERED HEADING
                          Version 1

            Permission is hereby granted, free of charge, to any person obtaining a copy of this software.
            ------------------------------
            1.  first item that is long enough to have been wrapped by its author
            2.  second item
                  "Term" shall mean the terms and conditions for use, reproduction, and distribution.
            """, ThirdPartyNotices.Reflow(text));
    }

    [Fact]
    public void Reflow_keeps_every_word()
    {
        var text = ThirdPartyNotices.Text("dotnet-runtime")!;
        var original = Words(Embedded("notices.dotnet-runtime.txt"));

        Assert.Equal(original, Words(text));
    }

    [Fact]
    public void The_embedded_file_reads_and_has_its_sections()
    {
        var document = ThirdPartyNotices.Document;

        Assert.Equal("Third-Party Notices", document.Title);
        Assert.Equal(["Packages", "Fonts", "Notices", "License texts", "Template"], document.Sections.Select(s => s.Title));
    }

    [Fact]
    public void A_sample_row_reads_as_written()
    {
        var table = ThirdPartyNotices.Document.Section("Packages")!.Table!;
        var row = Assert.Single(table.Rows, r => ThirdPartyNotices.Plain(r[0]) == "SQLitePCLRaw.*");

        Assert.Equal(["Package", "Version", "License", "Copyright", "Notice", "Source"], table.Header);
        Assert.Equal(
            ["SQLitePCLRaw.*", "2.1.13", "Apache-2.0", "Copyright 2014-2024 SourceGear, LLC", "–", "https://github.com/ericsink/SQLitePCL.raw"],
            row.Select(ThirdPartyNotices.Plain));
    }

    [Fact]
    public void Every_licence_named_in_a_table_has_its_text()
    {
        var document = ThirdPartyNotices.Document;
        var texts = document.Section("License texts")!.Blocks.OfType<NoticeHeading>().Select(h => h.Text).ToHashSet();
        var named = new[] { "Packages", "Fonts" }
            .Select(s => document.Section(s)!.Table!)
            .SelectMany(t => t.Rows.Select(r => ThirdPartyNotices.Plain(r[t.Column("License")])))
            .SelectMany(l => l.Split(" AND "))
            .ToHashSet();

        Assert.Empty(named.Except(texts));
        Assert.Empty(texts.Except(named));
    }

    [Fact]
    public void Every_licence_heading_is_followed_by_its_text()
    {
        var blocks = ThirdPartyNotices.Document.Section("License texts")!.Blocks;

        Assert.All(blocks.Select((b, i) => (b, i)).Where(x => x.b is NoticeHeading),
            x => Assert.IsType<NoticeCode>(blocks[x.i + 1]));
    }

    [Fact]
    public void Every_notice_named_in_a_row_is_listed_and_embedded()
    {
        var table = ThirdPartyNotices.Document.Section("Packages")!.Table!;
        var listed = ThirdPartyNotices.Notices.Select(n => n.Name).ToHashSet();
        var named = table.Rows.Select(r => ThirdPartyNotices.Plain(r[table.Column("Notice")]))
            .Where(n => n != "–")
            .SelectMany(n => n.Split(',', StringSplitOptions.TrimEntries))
            .ToHashSet();

        Assert.Empty(named.Except(listed));
        Assert.All(listed, n => Assert.False(string.IsNullOrWhiteSpace(ThirdPartyNotices.Text(n))));
        var embedded = typeof(ThirdPartyNotices).Assembly.GetManifestResourceNames()
            .Where(r => r.StartsWith("Neapnote.Ui.Legal.notices.", StringComparison.Ordinal));
        Assert.Equal(listed.Count, embedded.Count());
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("DOTNET-RUNTIME")]
    [InlineData("../dotnet-runtime")]
    [InlineData("notices.dotnet-runtime")]
    [InlineData("dotnet-runtime.txt")]
    [InlineData("LICENSE")]
    [InlineData("THIRD_PARTY_NOTICES.md")]
    public void Only_listed_names_are_looked_up(string name)
    {
        Assert.Null(ThirdPartyNotices.Text(name));
    }

    [Fact]
    public void The_licence_of_the_app_is_the_gpl()
    {
        Assert.StartsWith("GNU GENERAL PUBLIC LICENSE", ThirdPartyNotices.Text(ThirdPartyNotices.AppLicense)!.TrimStart());
    }

    private static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static string Embedded(string name)
    {
        using var stream = typeof(ThirdPartyNotices).Assembly.GetManifestResourceStream("Neapnote.Ui.Legal." + name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
