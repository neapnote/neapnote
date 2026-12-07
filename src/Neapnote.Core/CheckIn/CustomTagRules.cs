using System.Text.RegularExpressions;

namespace Neapnote.Core.CheckIn;

public enum CustomTagCheck
{
    Valid,
    Empty,
    TooLong,
    Duplicate,
    DescriptionTooLong,

    /// <summary>The label belongs to a hidden tag of the same field; showing that tag again is offered instead.</summary>
    HiddenDuplicate,
}

/// <summary>A label a new or renamed tag must not repeat. <see cref="Id"/> is the tag id.</summary>
public sealed record TagLabel(string Id, string Label, bool Hidden = false);

/// <param name="ExistingId">The tag whose label was repeated; set for <see cref="CustomTagCheck.Duplicate"/> and <see cref="CustomTagCheck.HiddenDuplicate"/>.</param>
public readonly record struct CustomTagVerdict(CustomTagCheck Check, string? ExistingId = null);

/// <summary>Validation of labels for custom tags. Labels are health data: never log them.</summary>
public static partial class CustomTagRules
{
    public const int MaxLength = 40;
    public const int MaxDescriptionLength = 200;

    /// <summary>Trims the label and collapses inner whitespace to single spaces.</summary>
    public static string Normalize(string? label) =>
        label is null ? "" : Whitespace().Replace(label, " ").Trim();

    /// <summary>The description trimmed; <c>null</c> when it is missing or blank.</summary>
    public static string? NormalizeDescription(string? description)
    {
        var trimmed = description?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <param name="existingLabels">Labels the new one must not repeat, compared without regard to case.</param>
    public static CustomTagCheck Check(string? label, IEnumerable<string> existingLabels, string? description = null) =>
        Evaluate(label, existingLabels.Select(l => new TagLabel("", l)), description).Check;

    /// <param name="existing">Labels the new one must not repeat, compared without regard to case. A visible match wins over a hidden one.</param>
    public static CustomTagVerdict Evaluate(string? label, IEnumerable<TagLabel> existing, string? description = null)
    {
        var normalized = Normalize(label);
        if (normalized.Length == 0)
        {
            return new CustomTagVerdict(CustomTagCheck.Empty);
        }

        if (normalized.Length > MaxLength)
        {
            return new CustomTagVerdict(CustomTagCheck.TooLong);
        }

        if (NormalizeDescription(description) is { Length: > MaxDescriptionLength })
        {
            return new CustomTagVerdict(CustomTagCheck.DescriptionTooLong);
        }

        var matches = existing
            .Where(e => string.Equals(Normalize(e.Label), normalized, StringComparison.CurrentCultureIgnoreCase))
            .ToList();
        if (matches.FirstOrDefault(m => !m.Hidden) is { } visible)
        {
            return new CustomTagVerdict(CustomTagCheck.Duplicate, visible.Id);
        }

        return matches.Count > 0
            ? new CustomTagVerdict(CustomTagCheck.HiddenDuplicate, matches[0].Id)
            : new CustomTagVerdict(CustomTagCheck.Valid);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
