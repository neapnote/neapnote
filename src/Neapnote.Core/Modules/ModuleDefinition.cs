namespace Neapnote.Core.Modules;

public enum Cardinality
{
    /// <summary>At most one entry per day; saving again updates it.</summary>
    OnePerDay,

    /// <summary>Any number of entries per day.</summary>
    Many,
}

/// <param name="PayloadType">The <see cref="Entries.ModulePayload"/> subtype holding the module's data.</param>
/// <param name="PayloadVersion">Current version of the payload JSON, stored as <c>payload_version</c>.</param>
/// <param name="UsesDetailLevels">
/// <c>false</c> for modules with a fixed form (Crash, Note); all their fields are visible at every level.
/// </param>
/// <param name="SupportsCopy">Whether "as yesterday" applies; <c>false</c> for a note, which belongs to its day.</param>
public sealed record ModuleDefinition(
    ModuleId Id,
    Type PayloadType,
    int PayloadVersion,
    Cardinality Cardinality,
    bool UsesDetailLevels,
    IReadOnlyList<FieldDefinition> Fields,
    bool SupportsCopy = true)
{
    public string Key => Id.ToKey();

    public string LabelKey => $"Module_{Id}";

    /// <summary>The key of the explanation of the module.</summary>
    public string HelpKey => $"ModuleHelp_{Id}";

    public IEnumerable<FieldDefinition> FieldsFor(DetailLevel level) => Fields.Where(f => f.IsVisibleAt(level));

    /// <summary>
    /// The detail levels worth offering: Minimal, every level at which a field appears, and Standard when the module
    /// records an intensity (buttons at Minimal, slider above). Modules with a fixed form only have Minimal.
    /// </summary>
    public IReadOnlyList<DetailLevel> AvailableLevels
    {
        get
        {
            if (!UsesDetailLevels)
            {
                return [DetailLevel.Minimal];
            }

            var all = Fields.SelectMany(f => f.SubFields.Prepend(f)).ToList();
            var levels = all.Select(f => f.MinLevel).Append(DetailLevel.Minimal).ToHashSet();
            if (all.Any(f => f.Key == "intensity"))
            {
                levels.Add(DetailLevel.Standard);
            }

            return levels.Order().ToList();
        }
    }

    /// <summary>The fields (including list item fields) that appear first at <paramref name="level"/>.</summary>
    public IReadOnlyList<FieldDefinition> FieldsAddedAt(DetailLevel level) =>
        level == DetailLevel.Minimal || !UsesDetailLevels
            ? []
            : Fields.SelectMany(f => f.SubFields.Prepend(f)).Where(f => f.MinLevel == level).ToList();

    /// <summary>Whether the intensity changes from three buttons to a slider at <paramref name="level"/> (see <see cref="Intensity"/>).</summary>
    public bool SwitchesIntensityToSliderAt(DetailLevel level) =>
        UsesDetailLevels
        && level == DetailLevel.Standard
        && Fields.Any(f => f.SubFields.Any(s => s.Key == "intensity"));

    /// <summary>The highest available level that is not above <paramref name="level"/>.</summary>
    public DetailLevel ClampLevel(DetailLevel level) =>
        AvailableLevels.Where(l => l <= level).DefaultIfEmpty(DetailLevel.Minimal).Max();

    public FieldDefinition? FindField(string key) => Fields.FirstOrDefault(f => f.Key == key);

    /// <summary>A TagSet field, at the top level or as a list item field (e.g. <c>kinds</c> within Pain).</summary>
    public FieldDefinition? FindTagField(string key) =>
        Fields.SelectMany(f => f.SubFields.Prepend(f)).FirstOrDefault(f => f.Key == key && f.Type == FieldType.TagSet);
}
