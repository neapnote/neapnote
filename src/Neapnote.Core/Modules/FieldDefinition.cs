namespace Neapnote.Core.Modules;

/// <summary>A built-in tag or choice option.</summary>
public sealed record CatalogItem(string Id, string LabelKey)
{
    /// <summary>The key of the explanation: <c>SymptomsTag_BrainFog</c> becomes <c>SymptomsTagHelp_BrainFog</c>.</summary>
    public string HelpKey
    {
        get
        {
            var separator = LabelKey.IndexOf('_');
            return $"{LabelKey[..separator]}Help{LabelKey[separator..]}";
        }
    }
}

/// <summary>
/// Describes one field of a module payload. <see cref="Key"/> equals the JSON property name.
/// </summary>
/// <param name="Range">Allowed values for Scale, EmojiScale, Duration and Number.</param>
/// <param name="MaxLength">Maximum length for Text.</param>
/// <param name="Options">Built-in tags for TagSet, the fixed options for Choice.</param>
/// <param name="SubFields">Fields of each item, for list fields such as TagSet with intensity or BodyMap.</param>
public sealed record FieldDefinition(
    string Key,
    FieldType Type,
    DetailLevel MinLevel,
    string LabelKey,
    ValueRange? Range,
    int? MaxLength,
    IReadOnlyList<CatalogItem> Options,
    IReadOnlyList<FieldDefinition> SubFields)
{
    /// <summary>Whether the field has an explanation of its own (long press on its label, page "Explanations").</summary>
    public bool HasHelp { get; init; }

    /// <summary>The key of the field explanation: <c>Energy_Mood</c> becomes <c>EnergyHelp_Mood</c>.</summary>
    public string HelpKey
    {
        get
        {
            var separator = LabelKey.IndexOf('_');
            return $"{LabelKey[..separator]}Help{LabelKey[separator..]}";
        }
    }

    public bool IsVisibleAt(DetailLevel level) => MinLevel <= level;
}
