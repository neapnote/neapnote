using Neapnote.Core.Modules;

namespace Neapnote.Ui.Tour;

public enum TourKind
{
    Short,
    Detailed,
}

/// <summary>One stop of the tour.</summary>
/// <param name="Route">The base-relative address of the screen.</param>
/// <param name="Target">CSS selector of the element to highlight.</param>
/// <param name="TitleKey">Resource key of the title.</param>
/// <param name="TextKey">Resource key of the text.</param>
public sealed record TourStep(string Route, string Target, string TitleKey, string TextKey);

/// <summary>Which steps a tour has. Steps about cards that are switched off are left out, so the step count stays true.</summary>
public static class TourPlan
{
    private static readonly TourStep Areas = new("", Marker("nav"), "Tour_AreasTitle", "Tour_AreasText");
    private static readonly TourStep DayBar = new("", Marker("today-days"), "Tour_DaysTitle", "Tour_DaysText");
    private static readonly TourStep HistoryCalendar = new("history", Marker("history-calendar"), "Tour_CalendarTitle", "Tour_CalendarText");
    private static readonly TourStep HistoryCharts = new("history", Marker("history-range"), "Tour_ChartsTitle", "Tour_ChartsText");
    private static readonly TourStep Analysis = new("analysis", Marker("nav-analysis"), "Tour_AnalysisTitle", "Tour_AnalysisText");
    private static readonly TourStep Appearance = new("settings", Marker("settings-appearance"), "Settings_Appearance", "Tour_AppearanceText");
    private static readonly TourStep Modules = new("settings", Marker("settings-modules"), "Tour_ModulesTitle", "Tour_ModulesText");
    private static readonly TourStep Report = new("settings", Marker("settings-report"), "Settings_Report", "Tour_ReportText");
    private static readonly TourStep Health = new("settings", Marker("settings-health"), "Tour_HealthTitle", "Tour_HealthText");

    /// <param name="kind">The chosen tour.</param>
    /// <param name="todayCards">The cards of the Today screen, in their order.</param>
    /// <param name="healthConnect">Whether the device has Health Connect: the detailed tour then shows its entry.</param>
    public static IReadOnlyList<TourStep> For(TourKind kind, IReadOnlyList<ModuleId> todayCards, bool healthConnect = false)
    {
        var first = todayCards.Where(m => m != ModuleId.Crash).Select(m => (ModuleId?)m).FirstOrDefault();
        var card = first is { } module
            ? new TourStep("", Card(module), "Tour_CardTitle", "Tour_CardText")
            : null;
        var cardHeader = first is { } headed
            ? new TourStep("", $"{Card(headed)} .card__header", "Tour_HelpTitle", "Tour_HelpText")
            : null;
        var crash = todayCards.Contains(ModuleId.Crash)
            ? new TourStep("", Card(ModuleId.Crash), "Tour_CrashTitle", "Tour_CrashText")
            : null;

        TourStep?[] steps = kind == TourKind.Short
            ? [Areas, card, crash, HistoryCalendar, Modules]
            : [Areas, DayBar, card, cardHeader, crash, HistoryCalendar, HistoryCharts, Analysis,
                // Settings in the order of the hub, so the tour goes down it once and ends where it can be started again.
                Modules, Report, healthConnect ? Health : null, Appearance];

        return [.. steps.OfType<TourStep>()];
    }

    /// <summary>The marker a card slot of the Today screen carries.</summary>
    public static string CardMarker(ModuleId module) => $"card-{module}";

    private static string Card(ModuleId module) => Marker(CardMarker(module));

    private static string Marker(string name) => $"[data-tour=\"{name}\"]";
}
