using Neapnote.Core.Modules;

namespace Neapnote.Core.Report;

/// <summary>
/// What the person chose for a report: the period up to today, the modules whose charts appear, whether
/// hints and crash reviews are part of it and whether free text is (notes, "what came before", dose notes). Crashes are
/// always part of it (bands, list, figures), whatever the module selection.
/// </summary>
public sealed record ReportRequest(int Days, IReadOnlySet<ModuleId> Modules, bool IncludeHints, bool IncludeNotes)
{
    /// <summary>The period choice: 30, 90 or 180 days up to today.</summary>
    public static IReadOnlyList<int> DayChoices { get; } = [30, 90, 180];

    public const int DefaultDays = 90;

    public bool IsValid => DayChoices.Contains(Days);

    /// <summary>The first day of the period that ends with <paramref name="today"/>.</summary>
    public DateOnly FirstDay(DateOnly today) => today.AddDays(1 - Days);

    /// <summary>
    /// The modules whose entries are read: the chosen ones without crash and note (crashes are always read, notes only
    /// as free text with <see cref="IncludeNotes"/>).
    /// </summary>
    public IReadOnlyList<ModuleId> ModulesToLoad() =>
    [
        .. Modules.Where(m => m is not ModuleId.Crash and not ModuleId.Note)
            .Concat(IncludeNotes ? [ModuleId.Note] : [])
            .Distinct()
            .Order(),
    ];
}
