using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using Neapnote.Core.Modules;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Tests;

public class ExplanationTests
{
    private static readonly ResourceManager Resources = new(typeof(Strings).FullName!, typeof(Strings).Assembly);

    private static IEnumerable<string> AllHelpKeys() =>
        ModuleCatalog.All.Select(m => m.HelpKey)
            .Concat(ModuleCatalog.All
                .SelectMany(m => m.Fields.SelectMany(f => f.SubFields.Prepend(f)))
                .SelectMany(f => f.Options)
                .Select(o => o.HelpKey));

    private static IEnumerable<string> FieldHelpKeys() =>
        ModuleCatalog.All.SelectMany(m => m.Fields.SelectMany(f => f.SubFields.Prepend(f))).Where(f => f.HasHelp).Select(f => f.HelpKey);

    public static TheoryData<string> Cultures => new(UiCultures.Supported);

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Every_module_and_catalog_entry_has_an_explanation(string culture)
    {
        var info = culture == UiCultures.Default ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture);

        var missing = AllHelpKeys()
            .Where(key => string.IsNullOrWhiteSpace(Resources.GetString(key, info)))
            .ToList();

        Assert.Empty(missing);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Fields_with_help_have_a_text_that_keeps_to_the_wording_rules(string culture)
    {
        var info = culture == UiCultures.Default ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture);
        var keys = FieldHelpKeys().ToList();

        Assert.Equal(
            ["EnergyHelp_Overall", "EnergyHelp_Energy", "EnergyHelp_Mood", "SleepHelp_Awakenings", "StrainHelp_Physical", "StrainHelp_Cognitive",
             "StrainHelp_Emotional", "MovementHelp_Rating", "NutritionHelp_MealCount", "HydrationHelp_FluidSufficient", "HydrationHelp_SaltSufficient"],
            keys);
        Assert.All(keys, key =>
        {
            var text = Resources.GetString(key, info) ?? "";
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            Assert.False(Forbidden(culture).IsMatch(text), key);
        });
    }

    [Fact]
    public void Help_keys_are_unique_and_cover_every_catalog_item()
    {
        var keys = AllHelpKeys().ToList();

        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Equal(12 + 9 + 7 + 5 + 4 + 4, keys.Count);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Explanations_avoid_forbidden_wording(string culture)
    {
        var info = culture == UiCultures.Default ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture);

        var offenders = AllHelpKeys()
            .Where(key => Forbidden(culture).IsMatch(Resources.GetString(key, info) ?? ""))
            .ToList();

        Assert.Empty(offenders);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Reminder_texts_avoid_forbidden_wording(string culture)
    {
        var info = culture == UiCultures.Default ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture);
        var keys = ReminderKeys().ToList();

        Assert.NotEmpty(keys);
        Assert.DoesNotContain(keys, key => Forbidden(culture).IsMatch(Resources.GetString(key, info) ?? ""));
    }

    // The same text also appears on days that are already recorded.
    [Theory]
    [MemberData(nameof(Cultures))]
    public void The_notification_does_not_assume_a_missing_entry(string culture)
    {
        var info = culture == UiCultures.Default ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture);

        var text = Resources.GetString("Reminder_NotificationText", info) ?? "";

        Assert.NotEmpty(text);
        Assert.DoesNotMatch(
            @"(?i)\b(noch|nicht|kein\w*|fehl\w*|vergessen\w*|nachtragen|muss\w*|solltest|yet|not|missing|forgot\w*|must|should|still|\d+)\b",
            text);
    }

    private static IEnumerable<string> ReminderKeys() =>
        Resources.GetResourceSet(CultureInfo.InvariantCulture, true, true)!
            .Cast<System.Collections.DictionaryEntry>()
            .Select(e => (string)e.Key)
            .Where(k => k.StartsWith("Reminder_") || k.StartsWith("Settings_Reminder"));

    private static Regex Forbidden(string culture) => Wording.Forbidden(culture);

    // Claims of a connection and ratings (better/worse), as substrings, in every language.
    private const string Connection = "zusammenhang|correlat|relaci|correlaci|povezanost|korelacij";
    private const string Rating = @"besser|schlechter|better|worse|mejor|peor|bolj[ei]|lošij";

    private static Regex Trigger() => Wording.Trigger();

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Crash_texts_avoid_forbidden_wording_and_the_word_trigger(string culture)
    {
        var info = culture == UiCultures.Default ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture);
        var keys = Resources.GetResourceSet(CultureInfo.InvariantCulture, true, true)!
            .Cast<System.Collections.DictionaryEntry>()
            .Select(e => (string)e.Key)
            .Where(k => k.StartsWith("Crash_") || k.StartsWith("CrashError_") || k == "ModuleHelp_Crash")
            .ToList();

        Assert.NotEmpty(keys);
        var offenders = keys
            .Where(key =>
            {
                var text = Resources.GetString(key, info) ?? "";
                return Forbidden(culture).IsMatch(text) || Trigger().IsMatch(text);
            })
            .ToList();

        Assert.Empty(offenders);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void History_explanations_avoid_forbidden_wording_and_claims_of_connection(string culture)
    {
        var info = culture == UiCultures.Default ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture);
        string[] keys = ["History_Calendar", "History_NoValue", "History_CrashBar", "HistoryHelp_Calendar", "HistoryHelp_NoValue", "HistoryHelp_CrashBar"];

        var offenders = keys
            .Where(key =>
            {
                var text = Resources.GetString(key, info) ?? "";
                return string.IsNullOrWhiteSpace(text) || Forbidden(culture).IsMatch(text) || Trigger().IsMatch(text)
                    || Regex.IsMatch(text, Connection + "|" + Rating, RegexOptions.IgnoreCase);
            })
            .ToList();

        Assert.Empty(offenders);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void All_history_texts_avoid_forbidden_wording_and_any_claim_of_connection_or_rating(string culture)
    {
        var info = culture == UiCultures.Default ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture);
        var keys = Resources.GetResourceSet(CultureInfo.InvariantCulture, true, true)!
            .Cast<System.Collections.DictionaryEntry>()
            .Select(e => (string)e.Key)
            .Where(k => k.StartsWith("History_") || k.StartsWith("HistoryHelp_") || k.StartsWith("HistorySeries_") || k.StartsWith("HistorySeriesHelp_"))
            .ToList();

        Assert.True(keys.Count > 30);
        var offenders = keys
            .Where(key =>
            {
                var text = Resources.GetString(key, info) ?? "";
                return string.IsNullOrWhiteSpace(text) || Forbidden(culture).IsMatch(text) || Trigger().IsMatch(text)
                    || Regex.IsMatch(text, Connection + "|" + Rating + @"|tendencia|riesgo|rizi[kč]|predic|predvi|prognoz|trend|risk|risiko|vorhersage|predict", RegexOptions.IgnoreCase);
            })
            .ToList();

        Assert.Empty(offenders);
    }

    [Theory]
    [InlineData("Sich bewegen ist erlaubt.", false)]
    [InlineData("Das passiert wegen des Wetters.", true)]
    [InlineData("This causes pain.", true)]
    [InlineData("Eine Diagnose stellt die App nicht.", true)]
    public void The_forbidden_word_check_matches_whole_words(string text, bool expected)
    {
        Assert.Equal(expected, Forbidden("de").IsMatch(text));
    }
}
