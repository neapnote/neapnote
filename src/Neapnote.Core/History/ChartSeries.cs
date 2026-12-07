using Neapnote.Core.Health;
using Neapnote.Core.Modules;

namespace Neapnote.Core.History;

public enum SeriesKind
{
    /// <summary>A scale (condition, strength): a line on a fixed axis.</summary>
    Line,

    /// <summary>An amount (hours, count, litres): one bar per day.</summary>
    Bar,
}

/// <summary>The unit the values of a series are stored in (already converted: hours, litres).</summary>
public enum SeriesUnit
{
    Number,
    Hours,
    Minutes,
    Liters,
    Kilometers,
    Meters,
    Kilocalories,
    BeatsPerMinute,
    Milliseconds,
}

/// <summary>What the per-day notes of a series name: the ids of a symptom tag or of a body region.</summary>
public enum SeriesNoteKind
{
    None,
    SymptomTag,
    BodyRegion,
}

/// <summary>What was recorded in a period. Gaps are not counted. All values are null-free.</summary>
public sealed record SeriesStats(int Recorded, int Days, double Min, double Max, double Mean);

/// <summary>
/// One chart of a module: a value per day of the period, <c>null</c> for a gap (no entry, or an entry without this
/// field). A gap is never 0. <see cref="Axis"/> is fixed for lines and null for bars,
/// which start at 0. <see cref="Notes"/> (when <see cref="NoteKind"/> is set) names, per day, what the value belongs to:
/// the symptom or the body region that has the strongest value that day (several on a tie). <see cref="HelpKey"/> is the
/// explanation of the series, or null. <see cref="Module"/> is null for the heart values, which belong to no module.
/// </summary>
public sealed record ChartSeries(
    ModuleId? Module,
    string Key,
    string LabelKey,
    SeriesKind Kind,
    SeriesUnit Unit,
    ValueRange? Axis,
    DateOnly From,
    IReadOnlyList<double?> Values,
    string? HelpKey = null,
    SeriesNoteKind NoteKind = SeriesNoteKind.None,
    IReadOnlyList<IReadOnlyList<string>>? Notes = null)
{
    public int Days => Values.Count;

    public DateOnly DayAt(int index) => From.AddDays(index);

    /// <summary>Whether the values come from Health Connect (day values) rather than from the person's entries.</summary>
    public bool FromHealth { get; init; }

    /// <summary>For the sleep from Health Connect: the time per stage of each day (null for a day without stages).</summary>
    public IReadOnlyList<IReadOnlyDictionary<SleepStageKind, TimeSpan>?>? SleepStages { get; init; }

    /// <summary>Null when the period holds no value at all.</summary>
    public SeriesStats? Stats
    {
        get
        {
            var recorded = Values.OfType<double>().ToList();
            return recorded.Count == 0
                ? null
                : new SeriesStats(recorded.Count, Days, recorded.Min(), recorded.Max(), recorded.Average());
        }
    }
}

/// <summary>Whether a marker is set on a day. <see cref="No"/> exists for yes/no fields (hollow marker).</summary>
public enum Mark : byte
{
    None = 0,
    Yes = 1,
    No = 2,
}

/// <summary>
/// A row of markers: one tag (or yes/no field) over the days of the period. <see cref="TagId"/> is null for rows that
/// stand for a whole field; Core delivers ids only, the Ui resolves the label (hidden and unknown tags included).
/// </summary>
public sealed record MarkerRow(ModuleId Module, string FieldKey, string? TagId, DateOnly From, IReadOnlyList<Mark> Marks)
{
    /// <summary>
    /// Per day, a short preview of the text behind the mark (<see cref="NotePreview"/>), for the day ruler; only the
    /// note row has it. The full text never leaves the entry.
    /// </summary>
    public IReadOnlyList<string?>? Notes { get; init; }

    public int Days => Marks.Count;

    /// <summary>Days with any answer; the order of the rows follows it.</summary>
    public int Recorded => Marks.Count(m => m != Mark.None);

    public DateOnly DayAt(int index) => From.AddDays(index);
}

/// <summary>
/// All charts of one module. Modules without any value in the period are not delivered. <see cref="Health"/> are the
/// series from Health Connect, shown below the person's own.
/// </summary>
public sealed record ModuleSeries(ModuleId Module, IReadOnlyList<ChartSeries> Series, IReadOnlyList<MarkerRow> Markers)
{
    public IReadOnlyList<ChartSeries> Health { get; init; } = [];
}
