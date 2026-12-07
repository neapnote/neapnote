using System.Globalization;
using Microsoft.Extensions.Localization;
using Neapnote.Core.Analysis;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Analysis;

/// <summary>
/// The words of the analysis page. Every feature has two forms per direction: the name for the title
/// ("high resting heart rate") and the phrase for the observation ("a high resting heart rate (at least 68 bpm)").
/// Own tags and medications have no key; they appear in a neutral frame: entry “Ibuprofen”.
/// </summary>
public sealed class AnalysisText(IStringLocalizer<Strings> l, CultureInfo culture, AppSettings settings)
{
    public const string NameArea = "AnalysisName";
    public const string PhraseArea = "AnalysisPhrase";

    /// <summary>The culture of the page: number formats, and the order of names in lists.</summary>
    public CultureInfo Culture => culture;

    /// <summary>The key part of a condition: "sleep.quality.low" gives "SleepQualityLow"; null for own tags.</summary>
    public static string? KeyPart(AnalysisCondition condition) =>
        IsOwnTag(condition.Feature) ? null : string.Concat(condition.Key.Split('.', ':').Select(Capitalize));

    /// <summary>Own tags and medications: the option is not in the catalog of the field.</summary>
    public static bool IsOwnTag(AnalysisFeature feature) =>
        feature is { Option: { } option, Module: { } module, Field: var field }
        && module switch
        {
            ModuleId.Medication => true,
            ModuleId.Movement when field == "activities" => ModuleCatalog.ActivityTags.All(t => t.Id != option),
            ModuleId.Nutrition when field == "tags" => ModuleCatalog.NutritionTags.All(t => t.Id != option),
            _ => false,
        };

    public string Name(AnalysisCondition condition) => Form(NameArea, condition);

    /// <summary>The phrase with its threshold: "little sleep (at most 5 h 35 min)".</summary>
    public string Phrase(AnalysisCondition condition) =>
        AnalysisThreshold.Format(condition, culture, l) is { } threshold
            ? l["Analysis_WithThreshold", Form(PhraseArea, condition), threshold].Value
            : Form(PhraseArea, condition);

    public string Name(AnalysisHint hint) =>
        hint.Second is { } second ? l["Analysis_Pair", Name(hint.First), Name(second)].Value : Name(hint.First);

    public string Phrase(AnalysisHint hint) =>
        hint.Second is { } second ? l["Analysis_Pair", Phrase(hint.First), Phrase(second)].Value : Phrase(hint.First);

    public string Title(AnalysisHint hint) => l["Analysis_HintTitle", Name(hint)].Value;

    /// <summary>"Before 5 of 8 crashes, the 3 days before included … (otherwise before 22 % of days)."</summary>
    public string Observation(AnalysisHint hint) =>
        l["Analysis_Observation", hint.CrashesWith, hint.CrashesKnown, Phrase(hint), Percent(hint.ExpectedShare)].Value;

    public string Basis(AnalysisHint hint, int usableDays) =>
        l["Analysis_Basis", usableDays, hint.CrashesKnown, Strength(hint.Strength)].Value;

    /// <summary>
    /// The basis in the report: without the strength (the chip shows it) and with the months analysed, "572 days
    /// analysed, 25 crashes (Nov 2024 – Nov 2026)".
    /// </summary>
    public string ReportBasis(AnalysisHint hint, int usableDays, DateOnly from, DateOnly to) =>
        l["Report_HintBasis", usableDays, hint.CrashesKnown, MonthYear(from), MonthYear(to)].Value;

    /// <summary>
    /// "Nov 2024" / "Nov. 2024": the abbreviation as in a date (the genitive form; without a day .NET would take the
    /// stand-alone form, in German "Nov" without the dot).
    /// </summary>
    public string MonthYear(DateOnly day) =>
        $"{culture.DateTimeFormat.AbbreviatedMonthGenitiveNames[day.Month - 1]} {day.Year.ToString(culture)}";

    public string Strength(HintStrength strength) => l[strength switch
    {
        HintStrength.Strong => "Analysis_StrengthClear",
        HintStrength.Medium => "Analysis_StrengthMedium",
        _ => "Analysis_StrengthWeak",
    }].Value;

    /// <summary>The descriptive day view: how often a crash followed a day with the condition.</summary>
    public IReadOnlyList<string> DayView(AnalysisHint hint)
    {
        var days = hint.Days;
        var with = Percent(days.DaysWith == 0 ? 0 : days.RateWith);
        var without = Percent(days.DaysWithout == 0 ? 0 : days.RateWithout);
        return
        [
            l["Analysis_DayViewDays", days.DaysWith, Phrase(hint)].Value,
            days.DaysWithCrash == 1
                ? l["Analysis_DayViewCasesOne", with, without].Value
                : l["Analysis_DayViewCasesOther", days.DaysWithCrash, with, without].Value,
        ];
    }

    public string TypicalLag(AnalysisHint hint) =>
        hint.TypicalLag == 1 ? l["Analysis_TypicalLagOne"].Value : l["Analysis_TypicalLagOther", hint.TypicalLag].Value;

    public string LagDay(int lag) => lag == 1 ? l["Analysis_LagDayOne"].Value : l["Analysis_LagDayOther", lag].Value;

    /// <summary>A mean of the lag table in the unit of the feature; "–" without one.</summary>
    public string Mean(AnalysisFeature feature, double? mean) =>
        mean is { } m && AnalysisThreshold.Formats.TryGetValue(feature.Key, out var format)
            ? MeanValue(m, format)
            : mean is { } plain ? AnalysisThreshold.Number(plain, culture) : "–";

    /// <summary>Cohen's d with one decimal and a real minus sign.</summary>
    public string EffectSize(double? d) =>
        d is { } v ? Math.Round(v, 1).ToString("0.0", culture).Replace('-', '−') : "–";

    /// <summary>A share in percent, "&lt; 1" for a share above zero that would round to 0.</summary>
    public string Percent(double share)
    {
        var percent = Math.Round(share * 100, MidpointRounding.AwayFromZero);
        return share > 0 && percent == 0 ? l["Analysis_PercentBelowOne"].Value : percent.ToString("0", culture);
    }

    // ---- Crash review ----

    /// <summary>Formats of the numbers only the crash review shows.</summary>
    private static readonly IReadOnlyDictionary<string, ValueFormat> ReviewFormats = new Dictionary<string, ValueFormat>(StringComparer.Ordinal)
    {
        ["symptoms.max"] = new(ValueKind.Scale, 0, 10),
        ["pain.max"] = new(ValueKind.Scale, 0, 10),
        ["pain.count"] = new(ValueKind.Count, 0, null),
    };

    /// <summary>
    /// The column of a feature in the report's CSV: its name with the unit of the raw values in the
    /// file, "Time in movement (min)", "Sleep quality (1–5)", "Fluids (ml)"; yes/no and counts without a unit.
    /// </summary>
    public string CsvHeader(AnalysisFeature feature)
    {
        var name = FeatureName(feature);
        if (!feature.Continuous || ReviewFormat(feature) is not { } format)
        {
            return name;
        }

        string? unit = format.Kind switch
        {
            ValueKind.Level or ValueKind.Scale when format.Max is { } max =>
                $"{AnalysisThreshold.Number(format.Min, culture)}–{AnalysisThreshold.Number(max, culture)}",
            ValueKind.Minutes => l["Report_UnitMinutes"].Value,
            ValueKind.Milliliters => l["Report_UnitMilliliters"].Value,
            ValueKind.Liters => l["History_UnitShortLiters"].Value,
            ValueKind.BeatsPerMinute => l["History_UnitShortBpm"].Value,
            ValueKind.Milliseconds => l["History_UnitShortMilliseconds"].Value,
            ValueKind.Kilocalories => l["History_UnitShortKilocalories"].Value,
            _ => null,
        };
        return unit is null ? name : $"{name} ({unit})";
    }

    /// <summary>
    /// The name of a feature without a direction, as a row title: "Sleep quality", "Strongest symptom", "Coffee",
    /// "Nausea", "Entry “Ibuprofen”".
    /// </summary>
    public string FeatureName(AnalysisFeature feature)
    {
        string name;
        if (feature.Continuous)
        {
            name = l[$"AnalysisFeature_{FeaturePart(feature)}"].Value;
        }
        else if (feature is { Module: ModuleId.Symptoms, Option: { } symptom })
        {
            name = ModuleCatalog.SymptomTags.Any(t => t.Id == symptom)
                ? l[$"SymptomsTag_{Capitalize(symptom)}"].Value
                : settings.CustomTagsFor(ModuleId.Symptoms, feature.Field).FirstOrDefault(t => t.Id == symptom)?.Label is { } label
                    ? l[$"{NameArea}_Entry", label].Value
                    : l[$"{NameArea}_UnnamedEntry"].Value;
        }
        else
        {
            name = Name(new AnalysisCondition(feature, ConditionCut.Present, null));
        }

        return name.Length == 0 ? name : char.ToUpper(name[0], culture) + name[1..];
    }

    /// <summary>
    /// Yes/no features whose name carries a direction ("not enough fluids"); hiding names the feature itself.
    /// Every other built-in yes/no name already is the feature ("coffee", "period").
    /// </summary>
    private static readonly HashSet<string> DirectedYesNo = new(StringComparer.Ordinal)
    {
        "hydration.fluidSufficient:no",
        "hydration.saltSufficient:no",
    };

    /// <summary>
    /// The name of a feature without a direction as it stands inside a sentence ("Hide sleep quality", "HRV", "entry
    /// “Ibuprofen”"): built-in names come from their own strings, so nothing is lowered by rule; names typed by the person
    /// (own tags, medications) keep their spelling inside the entry frame. <c>null</c> when there is no name: a deleted own
    /// tag or a key no string exists for.
    /// </summary>
    public string? InlineName(AnalysisFeature feature)
    {
        if (feature.Continuous || DirectedYesNo.Contains(feature.Key)
            || feature is { Module: ModuleId.Symptoms, Option: { } id } && ModuleCatalog.SymptomTags.Any(t => t.Id == id))
        {
            var name = l[$"AnalysisInline_{FeaturePart(feature)}"];
            return name.ResourceNotFound ? null : name.Value;
        }

        if (feature is not { Module: { } module, Option: { } option })
        {
            return null;
        }

        if (module == ModuleId.Symptoms || IsOwnTag(feature))
        {
            var label = settings.CustomTagsFor(module, feature.Field).FirstOrDefault(t => t.Id == option)?.Label;
            return label is null ? null : l[$"{NameArea}_Entry", label].Value;
        }

        var builtIn = l[$"{NameArea}_{FeaturePart(feature)}"];
        return builtIn.ResourceNotFound ? null : builtIn.Value;
    }

    /// <summary>The inline name, or "entry without a name" like the rest of the page for a deleted own tag.</summary>
    public string InlineNameOrUnnamed(AnalysisFeature feature) => InlineName(feature) ?? l[$"{NameArea}_UnnamedEntry"].Value;

    /// <summary>The name of a stored key, also without a current feature; <c>null</c> when it has none.</summary>
    public string? InlineName(string key) => AnalysisVisibility.FeatureOf(key) is { } feature ? InlineName(feature) : null;

    /// <summary>"Entry without a name 2": the n-th hidden key without a name, so that every line reads differently.</summary>
    public string UnnamedInline(int number) => l["AnalysisInline_UnnamedNumbered", number].Value;

    /// <summary>The name in the list of hidden features and in the undo line: "Sleep quality", "Fluids (self-rated)".</summary>
    public string ListName(string inlineName) => Upper(inlineName);

    /// <summary>"Hide sleep quality" / "Schlafqualität ausblenden".</summary>
    public string HideLabel(string inlineName) => Upper(l["Analysis_HideFeature", inlineName].Value);

    /// <summary>"Show sleep quality" / "Schlafqualität einblenden".</summary>
    public string ShowLabel(string inlineName) => Upper(l["Analysis_ShowFeature", inlineName].Value);

    /// <summary>
    /// The first letter of a sentence in upper case: the German label begins with the name ("Stärkstes Symptom
    /// ausblenden"). Only ever raises a letter; a name typed by the person is never the first word (entry frame).
    /// </summary>
    private string Upper(string text) => text.Length == 0 ? text : char.ToUpper(text[0], culture) + text[1..];

    /// <summary>"on average 8.3 of 10 · otherwise 4.6", "on 2 of 3 days · otherwise on 18 % of days".</summary>
    public string ReviewValue(CrashReviewRow row)
    {
        if (!row.Feature.Continuous)
        {
            return l[YesNoValueKey(row.Feature), row.DaysWith, row.DaysKnown, Percent(row.BaselineMean)].Value;
        }

        var format = ReviewFormat(row.Feature);
        return format?.Kind is ValueKind.Level or ValueKind.Scale
            ? l["CrashReview_NumberValue", l["Analysis_OfScale", OneDecimal(row.WindowMean), AnalysisThreshold.Number(format.Max!.Value, culture)].Value,
                OneDecimal(row.BaselineMean)].Value
            : l["CrashReview_NumberValue", ReviewNumber(row.WindowMean, format), ReviewNumber(row.BaselineMean, format)].Value;
    }

    /// <summary>
    /// Yes/no features known only on some days name their denominator: activities only on days with
    /// an activity, food and medication only on days with an entry of their module. "On 2 of 2 days · otherwise on 61 %"
    /// would read as if every day counted.
    /// </summary>
    public static string YesNoValueKey(AnalysisFeature feature) => feature switch
    {
        { Module: ModuleId.Movement, Field: "activities" } => "CrashReview_YesNoValueActivity",
        { Module: ModuleId.Nutrition, Field: "tags" } => "CrashReview_YesNoValueNutrition",
        { Module: ModuleId.Medication, Field: "items" } => "CrashReview_YesNoValueMedication",
        _ => "CrashReview_YesNoValue",
    };

    /// <summary>The direction for screen readers; the page shows it with the strip.</summary>
    public string ReviewDirection(CrashReviewRow row, bool report = false) =>
        l[(row.WindowMean < row.BaselineMean, report) switch
        {
            (true, false) => "CrashReview_Below",
            (false, false) => "CrashReview_Above",
            (true, true) => "Report_ReviewBelow",
            (false, true) => "Report_ReviewAbove",
        }].Value;

    /// <summary>The three days before the crash: "Oct 23 – Oct 25".</summary>
    public string ReviewDays(CrashReview review) =>
        l["CrashReview_DateRange", ShortDate(review.WindowFirst), ShortDate(review.WindowLast)].Value;

    /// <summary>Names in a line ("Nausea, Alcohol").</summary>
    public string FeatureList(IEnumerable<AnalysisFeature> features) => string.Join(", ", features.Select(FeatureName));

    private static ValueFormat? ReviewFormat(AnalysisFeature feature) =>
        AnalysisThreshold.Formats.GetValueOrDefault(feature.Key) ?? ReviewFormats.GetValueOrDefault(feature.Key);

    /// <summary>A mean with its unit; large counts whole ("4,213 steps" reads better than "4,213.3").</summary>
    private string ReviewNumber(double mean, ValueFormat? format) => format switch
    {
        null => AnalysisThreshold.Number(mean, culture),
        { Kind: ValueKind.Milliliters } => AnalysisThreshold.Value(Math.Round(mean / 10) * 10, format, culture, l),
        { Kind: ValueKind.Liters } => AnalysisThreshold.Value(Math.Round(mean, 2), format, culture, l),
        _ => AnalysisThreshold.Value(Math.Abs(mean) >= 100 ? Math.Round(mean) : Math.Round(mean, 1), format, culture, l),
    };

    private string OneDecimal(double value) => Math.Round(value, 1).ToString("0.0", culture);

    /// <summary>"Oct 23" / "23. Okt.": a day without the year.</summary>
    public string ShortDate(DateOnly day)
    {
        var format = culture.DateTimeFormat;
        return day.ToString(format.MonthDayPattern.Replace("MMMM", "MMM"), format);
    }

    private static string FeaturePart(AnalysisFeature feature) =>
        string.Concat(feature.Key.Split('.', ':').Select(Capitalize));

    private string MeanValue(double mean, ValueFormat format) => format.Kind switch
    {
        // A mean of a scale is a plain number; "level 3.4 of 5" would read oddly.
        ValueKind.Level or ValueKind.Scale => mean.ToString("0.0", culture),
        _ => AnalysisThreshold.Value(mean, format, culture, l),
    };

    private string Form(string area, AnalysisCondition condition)
    {
        if (KeyPart(condition) is { } part)
        {
            return l[$"{area}_{part}"].Value;
        }

        var feature = condition.Feature;
        var label = settings.CustomTagsFor(feature.Module!.Value, feature.Field).FirstOrDefault(t => t.Id == feature.Option)?.Label;
        return label is null ? l[$"{area}_UnnamedEntry"].Value : l[$"{area}_Entry", label].Value;
    }

    private static string Capitalize(string part) => part.Length == 0 ? part : char.ToUpperInvariant(part[0]) + part[1..];
}
