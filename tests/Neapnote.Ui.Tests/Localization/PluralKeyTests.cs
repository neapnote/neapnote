using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using Neapnote.Ui.Localization;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Tests.Localization;

/// <summary>
/// Every key with a plural part in any language, with the arguments the Ui passes (same types, see the call site).
/// A plural part needs a number; this list keeps a key from getting one without a look at its call site.
/// </summary>
public partial class PluralKeyTests
{
    private static readonly ResourceManager Resources = new(typeof(Strings).FullName!, typeof(Strings).Assembly);

    /// <summary>Key → arguments as the Ui passes them; each count is replaced by 1, 2, 5, 11, 21 and 22 in turn.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int, object[]>> Calls = new Dictionary<string, Func<int, object[]>>(StringComparer.Ordinal)
    {
        // Home.razor: int _skipped
        ["Today_UnreadableEntries"] = n => [n],
        // History.razor: int SkippedCount
        ["History_UnreadableEntries"] = n => [n],
        // AnalysisText.DayView: int DaysWith, phrase
        ["Analysis_DayViewDays"] = n => [n, "Schlaf"],
        // ReportModuleSection: int yes, int no
        ["Report_MarkerYesNo"] = n => [n, n],
        // HistoryModuleCard, ReportModuleSection: label, int yes, int no, int days
        ["History_MarkerSummaryYesNo"] = n => ["Kaffee", n, n, n],
        // RestorePage: int HealthDayCount / HealthDaysAdded
        ["Restore_PreviewHealthDays"] = n => [n],
        ["Restore_MergeHealthDays"] = n => [n],
        // Home.razor: int Entries, int Skipped, int HealthDays
        ["Today_RestoredHealth"] = n => [n, n],
        ["Today_MergedHealth"] = n => [n, n, n],
        // AnalysisText.YesNoValue: int with, int days, percent string
        ["CrashReview_YesNoValue"] = n => [n, n, "12"],
        ["CrashReview_YesNoValueActivity"] = n => [n, n, "12"],
        ["CrashReview_YesNoValueNutrition"] = n => [n, n, "12"],
        ["CrashReview_YesNoValueMedication"] = n => [n, n, "12"],
        // CrashText.Since: int days
        ["Crash_RunningDays"] = n => [n],
        // PainCard.SelectionName: int count
        ["Pain_SelectionCount"] = n => [n],
        // HealthSourceSheet: int Days
        ["Health_SourceDays"] = n => [n],
        // MovementCard: steps and pushes formatted with "N0" before
        ["Health_Steps"] = n => [n.ToString("N0", CultureInfo.InvariantCulture)],
        ["Health_Pushes"] = n => [n.ToString("N0", CultureInfo.InvariantCulture)],
        // AnalysisText: int lag
        ["Analysis_TypicalLagOther"] = n => [n],
        ["Analysis_LagDayOther"] = n => [n],
        // AnalysisThreshold: the count formatted with the culture
        ["Analysis_TimesOther"] = n => [n.ToString(CultureInfo.InvariantCulture)],
        // AnalysisText.DayView: int with crash, percent strings
        ["Analysis_DayViewCasesOther"] = n => [n, "40", "12"],
        // AnalysisView: name, int others
        ["Analysis_HiddenWithOthersOther"] = n => ["Kaffee", n],
        // AnalysisHint: int with, int crashes, phrase, percent string
        ["Analysis_Observation"] = n => [n, n, "Schlaf", "12"],
        // ReportPage: int pages
        ["ReportPage_PreviewPages"] = n => [n],
    };

    public static TheoryData<string> Cultures => new(UiCultures.Supported);

    [Fact]
    public void Every_key_with_a_plural_part_is_listed()
    {
        var withPlural = UiCultures.Supported
            .SelectMany(c => Entries(c).Where(e => e.Value.Contains(":" + PluralFormat.Prefix, StringComparison.Ordinal)).Select(e => e.Key))
            .Distinct()
            .Order(StringComparer.Ordinal);

        Assert.Equal(withPlural, Calls.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Plural_keys_format_with_the_values_of_the_ui(string culture)
    {
        var info = CultureInfo.GetCultureInfo(culture);
        var entries = Entries(culture);

        Assert.All(Calls, call => Assert.All(new[] { 1, 2, 5, 11, 21, 22 }, n =>
        {
            var text = PluralFormat.Format(info, entries[call.Key], call.Value(n));
            Assert.DoesNotContain("#", text, StringComparison.Ordinal);
            Assert.DoesNotMatch(Placeholder(), text);
        }));
    }

    private static Dictionary<string, string> Entries(string culture)
    {
        var info = culture == UiCultures.Default ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture);
        return Resources.GetResourceSet(info, createIfNotExists: true, tryParents: false)!
            .Cast<DictionaryEntry>()
            .ToDictionary(e => (string)e.Key, e => (string)e.Value!, StringComparer.Ordinal);
    }

    [GeneratedRegex(@"\{\d")]
    private static partial Regex Placeholder();
}
