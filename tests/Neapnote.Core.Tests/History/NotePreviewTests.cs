using Neapnote.Core.History;

namespace Neapnote.Core.Tests.History;

public class NotePreviewTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n\t ")]
    public void A_text_without_content_has_no_preview(string? text) => Assert.Null(NotePreview.Of(text));

    [Fact]
    public void A_short_text_stays_whole() => Assert.Equal("Gut geschlafen", NotePreview.Of("  Gut geschlafen \n"));

    [Fact]
    public void Line_breaks_and_runs_of_white_space_become_one_space() =>
        Assert.Equal("Müde nach dem Einkauf", NotePreview.Of("Müde\r\n\r\nnach   dem\tEinkauf"));

    [Fact]
    public void A_text_of_exactly_the_maximum_stays_whole()
    {
        var text = new string('a', NotePreview.MaxLength);

        Assert.Equal(text, NotePreview.Of(text));
    }

    [Fact]
    public void A_longer_text_is_cut_at_the_last_space_and_ends_with_an_ellipsis() =>
        Assert.Equal("Termin beim Arzt, danach sehr müde und…",
            NotePreview.Of("Termin beim Arzt, danach sehr müde und den ganzen Abend gelegen"));

    [Fact]
    public void A_long_word_is_cut_after_the_maximum()
    {
        var preview = NotePreview.Of(new string('x', 60));

        Assert.Equal(new string('x', NotePreview.MaxLength) + NotePreview.Ellipsis, preview);
    }

    [Fact]
    public void An_emoji_is_never_split_and_counts_as_one_character()
    {
        // Each family emoji is several code points joined; cutting inside would leave a broken glyph.
        var family = "👨‍👩‍👧";
        var text = string.Concat(Enumerable.Repeat(family, 12));

        var preview = NotePreview.Of(text, maxLength: 10);

        Assert.Equal(string.Concat(Enumerable.Repeat(family, 10)) + NotePreview.Ellipsis, preview);
    }

    [Fact]
    public void Umlauts_written_as_combining_marks_stay_together()
    {
        var text = "ü" + new string('b', 20);

        var preview = NotePreview.Of(text, maxLength: 1);

        Assert.Equal("ü" + NotePreview.Ellipsis, preview);
    }
}
