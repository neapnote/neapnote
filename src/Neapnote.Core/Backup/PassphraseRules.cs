namespace Neapnote.Core.Backup;

public enum PassphraseStrength
{
    TooShort,
    Weak,
    Fair,
    Good,
    Strong,
}

/// <summary>
/// Passphrase requirements. The strength is a coarse heuristic on length and variety, not an
/// entropy proof; a generated passphrase is always <see cref="PassphraseStrength.Strong"/>.
/// </summary>
public static class PassphraseRules
{
    public const int MinLength = 12;

    public static PassphraseStrength Evaluate(string? passphrase)
    {
        if (passphrase is null || passphrase.Length < MinLength)
        {
            return PassphraseStrength.TooShort;
        }

        // Only the suggestion (or an equivalent: six or more words of the shipped list) is "strong". It is checked
        // first: its strength comes from the words, and a chain of words can repeat few letters (the variety rule
        // below rated about 1 in 200 suggestions "weak"). Anything typed by hand is at most "good", and only from
        // 20 characters; below that it is at most "fair".
        if (IsWordListPassphrase(passphrase))
        {
            return PassphraseStrength.Strong;
        }

        // Few distinct characters ("aaaaaaaaaaaa", "abababababab") are weak at any length.
        if (passphrase.Distinct().Count() * 3 < passphrase.Length || passphrase.Distinct().Count() < 5)
        {
            return PassphraseStrength.Weak;
        }

        var classes = 0;
        classes += passphrase.Any(char.IsLower) ? 1 : 0;
        classes += passphrase.Any(char.IsUpper) ? 1 : 0;
        classes += passphrase.Any(char.IsDigit) ? 1 : 0;
        classes += passphrase.Any(c => !char.IsLetterOrDigit(c)) ? 1 : 0;

        // A single character class (only digits, only lowercase) counts one step lower.
        if (classes == 1)
        {
            return passphrase.Length switch
            {
                >= 24 => PassphraseStrength.Good,
                >= 20 => PassphraseStrength.Fair,
                _ => PassphraseStrength.Weak,
            };
        }

        return passphrase.Length >= 20 ? PassphraseStrength.Good : PassphraseStrength.Fair;
    }

    private static bool IsWordListPassphrase(string passphrase)
    {
        var words = passphrase.Split(['-', ' '], StringSplitOptions.RemoveEmptyEntries);
        return words.Length >= PassphraseGenerator.WordCount
            && words.Distinct().Count() >= PassphraseGenerator.WordCount - 1
            && words.All(w => PassphraseGenerator.Contains(w));
    }

    /// <summary>Whether the passphrase may be used. Weak but long enough is allowed; the UI shows the strength.</summary>
    public static bool IsAcceptable(string? passphrase) => passphrase is { Length: >= MinLength };
}
