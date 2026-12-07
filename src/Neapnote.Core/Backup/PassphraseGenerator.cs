using System.Security.Cryptography;

namespace Neapnote.Core.Backup;

/// <summary>
/// Suggests a passphrase of random words from the list shipped with the app (<c>wordlist.txt</c>, 1024 words, written
/// for this project). Six distinct words give just under 60 bits.
/// </summary>
public static class PassphraseGenerator
{
    public const int WordCount = 6;

    private static readonly Lazy<IReadOnlyList<string>> Words = new(LoadWords);

    private static readonly Lazy<HashSet<string>> Set = new(() => [.. Words.Value]);

    internal static IReadOnlyList<string> WordList => Words.Value;

    internal static bool Contains(string word) => Set.Value.Contains(word);

    public static string Generate() => Generate(RandomNumberGenerator.GetInt32);

    /// <summary>
    /// Draws <see cref="WordCount"/> distinct words (without replacement): a repeated word would make the chain
    /// look less like a list passphrase to <see cref="PassphraseRules"/>, and costs almost nothing (about 59.98 bits
    /// instead of 60).
    /// </summary>
    internal static string Generate(Func<int, int> nextBelow)
    {
        var remaining = Words.Value.ToList();
        var chosen = new string[WordCount];
        for (var i = 0; i < WordCount; i++)
        {
            var index = nextBelow(remaining.Count);
            chosen[i] = remaining[index];
            remaining.RemoveAt(index);
        }

        return string.Join('-', chosen);
    }

    private static IReadOnlyList<string> LoadWords()
    {
        using var stream = typeof(PassphraseGenerator).Assembly
            .GetManifestResourceStream("Neapnote.Core.Backup.wordlist.txt")
            ?? throw new InvalidOperationException("The word list resource is missing.");
        using var reader = new StreamReader(stream);
        var list = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0)
            {
                list.Add(line.Trim());
            }
        }

        return list;
    }
}
