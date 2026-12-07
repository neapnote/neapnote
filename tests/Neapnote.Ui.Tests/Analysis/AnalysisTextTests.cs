using System.Collections;
using System.Globalization;
using System.Resources;
using Neapnote.Core.Analysis;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Analysis;
using Neapnote.Ui.Resources;
using static Neapnote.Ui.Tests.Analysis.AnalysisTestData;

namespace Neapnote.Ui.Tests.Analysis;

public class AnalysisTextTests
{
    private static readonly ResourceManager Resources = new(typeof(Strings).FullName!, typeof(Strings).Assembly);

    /// <summary>Non-breaking spaces as plain ones, so the expected texts stay readable.</summary>
    private static string Plain(string text) => text.Replace(' ', ' ');

    private static IEnumerable<AnalysisCondition> Conditions(AnalysisFeature feature) =>
        feature.Continuous
            ? [new(feature, ConditionCut.Low, 1), new(feature, ConditionCut.High, 1)]
            : [new(feature, ConditionCut.Present, null)];

    private static HashSet<string> Keys(string culture) =>
        Resources.GetResourceSet(culture == "en" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture),
            createIfNotExists: true, tryParents: false)!
            .Cast<DictionaryEntry>().Select(e => (string)e.Key).ToHashSet();

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void Every_feature_has_a_name_and_a_phrase(string culture)
    {
        var keys = Keys(culture);
        var parts = AllFeatures().Where(f => !AnalysisText.IsOwnTag(f)).SelectMany(Conditions)
            .Select(c => AnalysisText.KeyPart(c)!).ToHashSet();

        Assert.Equal(64, parts.Count);
        foreach (var part in parts)
        {
            Assert.Contains($"{AnalysisText.NameArea}_{part}", keys);
            Assert.Contains($"{AnalysisText.PhraseArea}_{part}", keys);
        }

        // No key without a feature, apart from the frame for own tags.
        var known = parts.Append("Entry").Append("UnnamedEntry").ToHashSet();
        Assert.All(keys.Where(k => k.StartsWith(AnalysisText.NameArea + "_", StringComparison.Ordinal)
                                   || k.StartsWith(AnalysisText.PhraseArea + "_", StringComparison.Ordinal)),
            k => Assert.Contains(k[(k.IndexOf('_') + 1)..], known));
    }

    [Fact]
    public void Every_number_feature_has_a_format_and_own_tags_have_no_key()
    {
        var features = AllFeatures();

        Assert.Equal(features.Where(f => f.Continuous).Select(f => f.Key).Order(), AnalysisThreshold.Formats.Keys.Order());
        Assert.Equal(3, features.Count(AnalysisText.IsOwnTag));
        Assert.All(features.Where(AnalysisText.IsOwnTag), f => Assert.Equal(OwnTagId, f.Option));
    }

    public static TheoryData<string, string, string> Examples() => new()
    {
        { "sleep.quality.low:2", "niedrige Schlafqualität (Stufe 1–2 von 5)", "low sleep quality (level 1–2 of 5)" },
        { "strain.overall.high:8", "hohe Belastung (mindestens 8 von 10)", "high exertion (at least 8 of 10)" },
        { "sleep.durationMinutes.low:335", "wenig Schlaf (höchstens 5 h 35 min)", "little sleep (at most 5 h 35 min)" },
        { "hydration.fluidMilliliters.low:1250", "eine geringe Trinkmenge (höchstens 1,25 l)", "a low fluid intake (at most 1.25 l)" },
        { "sleep.awakenings.high:3", "häufiges Aufwachen (mindestens 3 Mal)", "waking up often (at least 3 times)" },
        { "hydration.saltSufficient:no", "nicht genug Salz", "not enough salt" },
        { "cycle.menstruating:yes", "die Periode", "the period" },
        { "cycle.phase:luteal", "die Lutealphase", "the luteal phase" },
        { "cycle.phase:ovulation", "den Eisprung", "ovulation" },
        { "movement.activities:walking", "Spaziergänge", "walks" },
        { "nutrition.tags:alcohol", "Alkohol", "alcohol" },
        { "nutrition.tags:histamineRich", "histaminreiches Essen", "histamine-rich food" },
        { "hc.sleep.low:350", "wenig Schlaf laut Health Connect (höchstens 5 h 50 min)", "little sleep according to Health Connect (at most 5 h 50 min)" },
        { "hc.restingHeartRate.high:68", "einen hohen Ruhepuls (mindestens 68 bpm)", "a high resting heart rate (at least 68 bpm)" },
        { "hc.steps.low:2400", "wenige Schritte (höchstens 2.400)", "few steps (at most 2,400)" },
    };

    private static AnalysisCondition Parse(string example)
    {
        var (key, threshold) = example.Split(':') is [var k, var t] && double.TryParse(t, CultureInfo.InvariantCulture, out var v)
            ? (k, (double?)v) : (example, null);
        if (threshold is null)
        {
            return Present(key);
        }

        var cut = key.EndsWith(".low", StringComparison.Ordinal) ? ConditionCut.Low : ConditionCut.High;
        return new AnalysisCondition(Feature(key[..key.LastIndexOf('.')]), cut, threshold);
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void The_template_examples_read_as_planned(string example, string de, string en)
    {
        var condition = Parse(example);

        Assert.Equal(de, Plain(Text("de").Phrase(condition)));
        Assert.Equal(en, Plain(Text("en").Phrase(condition)));
    }

    [Fact]
    public void A_single_hint_reads_as_planned()
    {
        var hint = Hint(Low("sleep.quality", 2), a: 5, c: 8, p: 0.22);

        Assert.Equal("Vor 5 von 8 Crashes gab es in den 3 Tagen davor niedrige Schlafqualität (Stufe 1–2 von 5) (sonst vor 22 % der Tage).",
            Plain(Text("de").Observation(hint)));
        Assert.Equal("Before 5 of 8 crashes, the 3 days before included low sleep quality (level 1–2 of 5) (otherwise before 22 % of days).",
            Plain(Text("en").Observation(hint)));
        Assert.Equal("Möglicher Zusammenhang: niedrige Schlafqualität", Text("de").Title(hint));
        Assert.Equal("Possible connection: high resting heart rate", Text("en").Title(Hint(High("hc.restingHeartRate", 68))));
        Assert.Equal("Möglicher Zusammenhang: hoher Ruhepuls", Text("de").Title(Hint(High("hc.restingHeartRate", 68))));
        Assert.Equal("Möglicher Zusammenhang: geringe Trinkmenge", Text("de").Title(Hint(Low("hydration.fluidMilliliters", 1000))));
        Assert.Equal("Möglicher Zusammenhang: Eisprung", Text("de").Title(Hint(Present("cycle.phase:ovulation"))));
    }

    [Fact]
    public void A_pair_reads_as_planned()
    {
        var hint = Hint(Low("sleep.quality", 2), High("strain.overall", 8), a: 6, c: 9, p: 0.04);

        Assert.Equal("Vor 6 von 9 Crashes gab es in den 3 Tagen davor niedrige Schlafqualität (Stufe 1–2 von 5) und hohe Belastung "
                     + "(mindestens 8 von 10) am selben Tag (sonst vor 4 % der Tage).", Plain(Text("de").Observation(hint)));
        Assert.Equal("Before 6 of 9 crashes, the 3 days before included low sleep quality (level 1–2 of 5) and high exertion "
                     + "(at least 8 of 10) on the same day (otherwise before 4 % of days).", Plain(Text("en").Observation(hint)));
        Assert.Equal("Möglicher Zusammenhang: niedrige Schlafqualität und hohe Belastung am selben Tag", Text("de").Title(hint));
        Assert.Equal("Possible connection: low sleep quality and high exertion on the same day", Text("en").Title(hint));
    }

    [Fact]
    public void Own_tags_stand_in_a_neutral_frame()
    {
        var settings = AppSettings.CreateDefaults() with
        {
            CustomTags = [new CustomTag(OwnTagId, ModuleId.Medication, "items", "Ibuprofen")],
        };
        var medication = Present("medication.items:" + OwnTagId);
        var mixed = Hint(High("hc.restingHeartRate", 68), medication);

        Assert.Equal("einen Eintrag „Ibuprofen“", Text("de", settings).Phrase(medication));
        Assert.Equal("an entry “Ibuprofen”", Text("en", settings).Phrase(medication));
        Assert.Equal("Eintrag „Ibuprofen“", Text("de", settings).Name(medication));
        Assert.Equal("einen hohen Ruhepuls (mindestens 68 bpm) und einen Eintrag „Ibuprofen“ am selben Tag",
            Plain(Text("de", settings).Phrase(mixed)));
        // A deleted own tag: the name is gone, the entry stays.
        Assert.Equal("einen Eintrag ohne Namen", Text("de").Phrase(medication));
        Assert.Equal("entry without a name", Text("en").Name(Present("nutrition.tags:" + OwnTagId)));
    }

    [Fact]
    public void Numbers_and_units_stay_together()
    {
        var phrase = Text("de").Phrase(Low("sleep.durationMinutes", 335));

        Assert.Contains("5 h 35 min", phrase);
        Assert.Contains("68 bpm", Text("de").Phrase(High("hc.restingHeartRate", 68)));
        Assert.Contains("22 %", Text("de").Observation(Hint(Low("sleep.quality", 2))));
    }

    [Theory]
    [InlineData("de", 60, "mindestens 1 h")]
    [InlineData("de", 45, "mindestens 45 min")]
    [InlineData("de", 1440, "24 h")]
    [InlineData("en", 125, "at least 2 h 5 min")]
    public void Durations_read_in_hours_and_minutes(string culture, int minutes, string expected) =>
        Assert.Equal(expected, Plain(AnalysisThreshold.Format(High("sleep.durationMinutes", minutes), CultureInfo.GetCultureInfo(culture),
            new FixedLocalizer(culture))!));

    [Theory]
    [InlineData("hydration.fluidMilliliters", 2000, "höchstens 2 l")]
    [InlineData("hydration.fluidMilliliters", 1500, "höchstens 1,5 l")]
    [InlineData("hydration.fluidMilliliters", 1234, "höchstens 1,234 l")]
    [InlineData("hc.hydration", 1.25, "höchstens 1,25 l")]
    [InlineData("hc.hydration", 2.0, "höchstens 2 l")]
    public void Litres_drop_trailing_zeros(string key, double threshold, string expected) =>
        Assert.Equal(expected, Plain(AnalysisThreshold.Format(Low(key, threshold), CultureInfo.GetCultureInfo("de"), new FixedLocalizer("de"))!));

    [Fact]
    public void At_the_end_of_the_range_the_value_stands_alone()
    {
        var de = Text("de");

        Assert.Equal("seltenes Aufwachen (0 Mal)", Plain(de.Phrase(Low("sleep.awakenings", 0))));
        Assert.Equal("hohe Belastung (10 von 10)", Plain(de.Phrase(High("strain.overall", 10))));
        Assert.Equal("niedrige Belastung (0 von 10)", Plain(de.Phrase(Low("strain.overall", 0))));
        Assert.Equal("niedrige Schlafqualität (Stufe 1 von 5)", de.Phrase(Low("sleep.quality", 1)));
        Assert.Equal("hohe Schlafqualität (Stufe 5 von 5)", de.Phrase(High("sleep.quality", 5)));
        Assert.Equal("hohe Schlafqualität (Stufe 4–5 von 5)", de.Phrase(High("sleep.quality", 4)));
        Assert.Equal("waking up rarely (at most 1 time)", Plain(Text("en").Phrase(Low("sleep.awakenings", 1))));
    }

    [Fact]
    public void Plurals_and_small_shares()
    {
        var de = Text("de");
        var en = Text("en");

        Assert.Equal("< 1", de.Percent(0.004));
        Assert.Equal("0", de.Percent(0));
        Assert.Equal("1", de.Percent(0.005));
        Assert.Contains("(sonst vor < 1 % der Tage)", Plain(de.Observation(Hint(Low("sleep.quality", 2), p: 0.003))));
        Assert.Equal("Meist begann der Crash 1 Tag danach.", de.TypicalLag(Hint(Low("sleep.quality", 2), byLag: [3, 1, 1])));
        Assert.Equal("The crash usually began 2 days later.", en.TypicalLag(Hint(Low("sleep.quality", 2), byLag: [1, 3, 1])));
        Assert.Equal("1 Tag davor", de.LagDay(1));
        Assert.Equal("3 days before", en.LagDay(3));

        var one = Hint(Low("sleep.quality", 2), days: new DayComparison(10, 1, 100, 5, 2, 0.1));
        Assert.Equal(["An 10 Tagen gab es niedrige Schlafqualität (Stufe 1–2 von 5).",
                "In 1 Fall begann innerhalb von 3 Tagen danach ein Crash (10 %, sonst 5 %)."],
            de.DayView(one).Select(Plain));
        var many = Hint(High("strain.overall", 8), days: new DayComparison(118, 16, 400, 28, 2, 0.1));
        Assert.Equal("In 16 cases a crash began within 3 days after (14 %, otherwise 7 %).", Plain(en.DayView(many)[1]));
    }

    [Fact]
    public void Lag_means_use_the_unit_of_the_feature()
    {
        var de = Text("de");

        Assert.Equal("6,1", de.Mean(Feature("strain.overall"), 6.14));
        Assert.Equal("6 h 12 min", Plain(de.Mean(Feature("hc.sleep"), 371.6)));
        Assert.Equal("1,5 l", Plain(de.Mean(Feature("hydration.fluidMilliliters"), 1500)));
        Assert.Equal("–", de.Mean(Feature("strain.overall"), null));
        Assert.Equal("−0,6", de.EffectSize(-0.62));
        Assert.Equal("1,1", de.EffectSize(1.08));
    }
}
