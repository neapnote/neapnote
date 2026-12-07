using Neapnote.Core.Backup;

namespace Neapnote.Core.Tests.Backup;

public class PassphraseTests
{
    [Fact]
    public void Word_list_has_1024_distinct_simple_words()
    {
        var words = PassphraseGenerator.WordList;

        Assert.Equal(1024, words.Count);
        Assert.Equal(1024, words.Distinct().Count());
        Assert.All(words, w => Assert.Matches("^[a-z]{4,7}$", w));
    }

    [Fact]
    public void No_word_is_a_prefix_of_another()
    {
        var words = PassphraseGenerator.WordList;

        var pairs = (from a in words from b in words where a != b && b.StartsWith(a, StringComparison.Ordinal) select $"{a}/{b}").ToList();

        Assert.Empty(pairs);
    }

    [Fact]
    public void No_two_words_differ_by_a_single_edit()
    {
        var words = PassphraseGenerator.WordList;

        var pairs = new List<string>();
        for (var i = 0; i < words.Count; i++)
        {
            for (var j = i + 1; j < words.Count; j++)
            {
                if (EditDistanceIsOne(words[i], words[j]))
                {
                    pairs.Add($"{words[i]}/{words[j]}");
                }
            }
        }

        Assert.Empty(pairs);
    }

    private static bool EditDistanceIsOne(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 1)
        {
            return false;
        }

        if (a.Length == b.Length)
        {
            return a.Zip(b).Count(p => p.First != p.Second) == 1;
        }

        var (shorter, longer) = a.Length < b.Length ? (a, b) : (b, a);
        return Enumerable.Range(0, longer.Length).Any(i => longer.Remove(i, 1) == shorter);
    }

    [Fact]
    public void Generated_passphrase_has_six_words_and_is_strong_and_acceptable()
    {
        var passphrase = PassphraseGenerator.Generate();

        Assert.Equal(PassphraseGenerator.WordCount, passphrase.Split('-').Length);
        Assert.True(PassphraseRules.IsAcceptable(passphrase));
        Assert.Equal(PassphraseStrength.Strong, PassphraseRules.Evaluate(passphrase));
    }

    [Fact]
    public void Every_generated_passphrase_is_strong()
    {
        // Was flaky: about 1 in 200 suggestions repeated few letters and failed the variety rule, and about 1 in
        // 10 000 repeated words.
        for (var i = 0; i < 10_000; i++)
        {
            var passphrase = PassphraseGenerator.Generate();
            Assert.Equal(PassphraseStrength.Strong, PassphraseRules.Evaluate(passphrase));
        }
    }

    [Fact]
    public void A_word_chain_with_few_distinct_letters_is_still_strong()
    {
        Assert.Equal(PassphraseStrength.Strong, PassphraseRules.Evaluate("differ-lantern-tinder-lentil-ahead-trowel"));
    }

    [Fact]
    public void Generator_uses_the_given_random_source()
    {
        var passphrase = PassphraseGenerator.Generate(_ => 0);

        // Always the first of the remaining words: the first six of the list, none twice.
        Assert.Equal(string.Join('-', PassphraseGenerator.WordList.Take(6)), passphrase);
    }

    [Fact]
    public void Two_generated_passphrases_differ()
    {
        Assert.NotEqual(PassphraseGenerator.Generate(), PassphraseGenerator.Generate());
    }

    [Theory]
    [InlineData(null, PassphraseStrength.TooShort)]
    [InlineData("", PassphraseStrength.TooShort)]
    [InlineData("short pass", PassphraseStrength.TooShort)]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaa", PassphraseStrength.Weak)]
    [InlineData("abababababab", PassphraseStrength.Weak)]
    [InlineData("123456789012", PassphraseStrength.Weak)]
    [InlineData("Correct7horse", PassphraseStrength.Fair)]
    [InlineData("Correct7horse!bat", PassphraseStrength.Fair)]
    [InlineData("Sommer2026!!", PassphraseStrength.Fair)]
    [InlineData("Sommer2026!!Urlaub", PassphraseStrength.Fair)]
    [InlineData("Sommer2026!!Urlaub am Meer", PassphraseStrength.Good)]
    [InlineData("correct horse battery staple", PassphraseStrength.Good)]
    [InlineData("12345678901234567890123", PassphraseStrength.Fair)]
    [InlineData("123456789012345", PassphraseStrength.Weak)]
    [InlineData("1234567890123456789012345", PassphraseStrength.Good)]
    public void Strength_is_graded(string? passphrase, PassphraseStrength expected)
    {
        Assert.Equal(expected, PassphraseRules.Evaluate(passphrase));
    }

    [Fact]
    public void Self_chosen_passphrase_is_never_strong_even_when_long()
    {
        var long_ = string.Join(' ', Enumerable.Repeat("Sommer2026!!", 5));

        Assert.NotEqual(PassphraseStrength.Strong, PassphraseRules.Evaluate(long_));
        Assert.NotEqual(PassphraseStrength.Strong, PassphraseRules.Evaluate("Sommer2026!!"));
    }

    [Fact]
    public void Six_words_of_the_list_are_strong_with_space_or_hyphen()
    {
        var words = PassphraseGenerator.WordList.Take(6).ToList();

        Assert.Equal(PassphraseStrength.Strong, PassphraseRules.Evaluate(string.Join(' ', words)));
        Assert.Equal(PassphraseStrength.Strong, PassphraseRules.Evaluate(string.Join('-', words)));
        Assert.NotEqual(PassphraseStrength.Strong, PassphraseRules.Evaluate(string.Join('-', words.Take(5))));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("12345678901", false)]
    [InlineData("123456789012", true)]
    public void Minimum_length_is_twelve(string? passphrase, bool expected)
    {
        Assert.Equal(expected, PassphraseRules.IsAcceptable(passphrase));
    }
}
