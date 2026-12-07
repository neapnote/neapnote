using Neapnote.Core.Platform;

namespace Neapnote.Core.Tests.Platform;

public class StartupCultureHintTests
{
    [Theory]
    [InlineData("de", "de")]
    [InlineData("en", "en")]
    [InlineData("de-AT", "de-AT")]
    [InlineData("sr-Latn-RS", "sr-Latn-RS")]
    [InlineData(" de ", "de")]
    public void Plausible_culture_names_are_kept(string value, string expected) =>
        Assert.Equal(expected, StartupCultureHint.Normalize(value));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("d")]
    [InlineData("deutsch")]
    [InlineData("de_DE")]
    [InlineData("de-")]
    [InlineData("12")]
    [InlineData("de-AT\n<script>")]
    public void Anything_else_counts_as_no_choice(string? value) =>
        Assert.Null(StartupCultureHint.Normalize(value));

    [Fact]
    public void Overlong_values_count_as_no_choice() =>
        Assert.Null(StartupCultureHint.Normalize("de-" + string.Join("-", Enumerable.Repeat("abcdefgh", 5))));
}
