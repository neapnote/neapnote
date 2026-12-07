using System.Collections;
using System.Globalization;
using System.Resources;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Analysis;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Analysis;
using Neapnote.Ui.Resources;
using static Neapnote.Ui.Tests.Analysis.AnalysisTestData;

namespace Neapnote.Ui.Tests.Analysis;

/// <summary>Marking features as not relevant: names, the hint cards, the crash review and the hidden list.</summary>
public class HideFeatureTests : UiTestContext
{
    private const string OwnSymptomId = "c:00000000000000000000000000000002";
    private static readonly DateOnly Start = new(2026, 10, 26);

    private IAppSettingsService SettingsService => Services.GetRequiredService<IAppSettingsService>();

    private IReadOnlyList<string> Stored => SettingsService.Current.Preferences.HiddenAnalysisFeatures ?? [];

    private Task HideAsync(params string[] keys) =>
        SettingsService.UpdatePreferencesAsync(p => p with { HiddenAnalysisFeatures = AnalysisVisibility.Normalize(keys) });

    private static List<AnalysisHint> Five() =>
    [
        Hint(Low("sleep.quality", 2), High("strain.overall", 8), a: 9, c: 14, p: 0.06, strength: HintStrength.Strong),
        Hint(High("strain.overall", 8), a: 10, c: 14, p: 0.28, strength: HintStrength.Medium),
        Hint(Low("hc.sleep", 335), a: 6, c: 13, p: 0.21, strength: HintStrength.Weak),
        Hint(Present("nutrition.tags:alcohol"), strength: HintStrength.Weak),
        Hint(High("hc.restingHeartRate", 68), strength: HintStrength.Weak),
    ];

    private static AnalysisRun RunOf(IReadOnlyList<AnalysisHint> hints, IReadOnlyList<CrashReviewItem>? reviews = null) =>
        new(new AnalysisResult(new AnalysisProgress(200, 12), 512, hints, hints, reviews?.Select(r => r.Review).ToList() ?? []), [], true,
            new AnalysisRunStats(0, 0, 0, 0, 0, 0, 0, 0, 0));

    private IRenderedComponent<AnalysisView> RenderView(AnalysisRun run, IReadOnlyList<CrashReviewItem>? reviews = null) =>
        Render<AnalysisView>(p => p.Add(v => v.Run, run).Add(v => v.Text, Text("en")).Add(v => v.Reviews, reviews ?? []));

    private static CrashReviewRow Number(string key) =>
        new(Feature(key), 1, 8, 4, 3, 6, 0, 10, [8, 8, 8], 60);

    private static CrashReview Review(params string[] rowKeys) =>
        new(Start, 61, rowKeys.Select(Number).ToList(), [AnalysisVisibility.FeatureOf("symptoms.items:nausea")!], []);

    private static CrashReviewItem Item(CrashReview review) => new(review, ["Oct 26 23:30 – Oct 27 02:15 · moderate"], false);

    private IEnumerable<string> Focused() =>
        JSInterop.Invocations.Where(i => i.Identifier.EndsWith("focus", StringComparison.Ordinal)).Select(i => i.Identifier);

    // ---------------------------------------------------------------- names

    public static TheoryData<string, string, string> HideLabels() => new()
    {
        { "sleep.quality", "Hide sleep quality", "Schlafqualität ausblenden" },
        { "hc.hrv", "Hide HRV", "HRV ausblenden" },
        { "hc.sleep", "Hide sleep according to Health Connect", "Schlaf laut Health Connect ausblenden" },
        { "symptoms.max", "Hide strongest symptom", "Stärkstes Symptom ausblenden" },
        { "symptoms.items:brainFog", "Hide brain fog", "Brain Fog ausblenden" },
        { "hydration.fluidSufficient:no", "Hide fluids (self-rated)", "Flüssigkeit (Einschätzung) ausblenden" },
        { "hydration.saltSufficient:no", "Hide salt (self-rated)", "Salz (Einschätzung) ausblenden" },
        { "nutrition.tags:histamineRich", "Hide histamine-rich food", "Histaminreiches Essen ausblenden" },
        { "cycle.menstruating:yes", "Hide period", "Periode ausblenden" },
    };

    [Theory]
    [MemberData(nameof(HideLabels))]
    public void Built_in_names_come_from_their_own_strings_without_a_direction(string key, string en, string de)
    {
        Assert.Equal(en, Text("en").HideLabel(Text("en").InlineName(key)!));
        Assert.Equal(de, Text("de").HideLabel(Text("de").InlineName(key)!));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void Every_built_in_feature_has_an_inline_name_and_no_string_is_left_over(string culture)
    {
        var text = Text(culture);
        var features = AllFeatures().Where(f => !AnalysisText.IsOwnTag(f))
            .Concat(FeatureExtractor.ReviewNumberKeys.Select(k => AnalysisVisibility.FeatureOf(k)!))
            .Concat(ModuleCatalog.SymptomTags.Select(t => AnalysisVisibility.FeatureOf("symptoms.items:" + t.Id)!)).ToList();

        foreach (var feature in features)
        {
            var name = text.InlineName(feature);
            Assert.False(string.IsNullOrWhiteSpace(name), feature.Key);
            Assert.DoesNotContain("_", name);
            Assert.DoesNotContain("not enough", name);
            Assert.DoesNotContain("nicht genug", name);
        }

        // Numbers: the list name is the row title of the review.
        Assert.All(features.Where(f => f.Continuous), f => Assert.Equal(text.FeatureName(f), text.ListName(text.InlineName(f)!)));

        var inlineKeys = Keys(culture).Where(k => k.StartsWith("AnalysisInline_", StringComparison.Ordinal)).ToHashSet();
        var used = features.Where(f => f.Continuous || f.Module == ModuleId.Symptoms || f.Key.StartsWith("hydration.", StringComparison.Ordinal) && !f.Continuous)
            .Select(f => "AnalysisInline_" + string.Concat(f.Key.Split('.', ':').Select(p => char.ToUpperInvariant(p[0]) + p[1..])))
            .Append("AnalysisInline_UnnamedNumbered").ToHashSet();
        Assert.Equal(used.Order(), inlineKeys.Order());
    }

    [Fact]
    public void English_names_are_lowered_only_by_their_strings_names_typed_by_the_person_keep_their_spelling()
    {
        var settings = AppSettings.CreateDefaults() with
        {
            CustomTags =
            [
                new CustomTag(OwnTagId, ModuleId.Medication, "items", "aspirin"),
                new CustomTag(OwnTagId, ModuleId.Nutrition, "tags", "Oat Milk"),
                new CustomTag(OwnSymptomId, ModuleId.Symptoms, "items", "POTS flare"),
            ],
        };
        var en = Text("en", settings);
        var de = Text("de", settings);

        Assert.Equal("Hide entry “aspirin”", en.HideLabel(en.InlineName("medication.items:" + OwnTagId)!));
        Assert.Equal("Hide entry “Oat Milk”", en.HideLabel(en.InlineName("nutrition.tags:" + OwnTagId)!));
        Assert.Equal("Hide entry “POTS flare”", en.HideLabel(en.InlineName("symptoms.items:" + OwnSymptomId)!));
        Assert.Equal("Eintrag „aspirin“ ausblenden", de.HideLabel(de.InlineName("medication.items:" + OwnTagId)!));
        Assert.Equal("Show entry “aspirin”", en.ShowLabel(en.InlineName("medication.items:" + OwnTagId)!));
        Assert.Equal("Entry “aspirin”", en.ListName(en.InlineName("medication.items:" + OwnTagId)!));
    }

    [Fact]
    public void A_deleted_tag_or_a_foreign_key_has_no_name()
    {
        Assert.Null(Text("en").InlineName("medication.items:" + OwnTagId));
        Assert.Null(Text("en").InlineName("symptoms.items:" + OwnSymptomId));
        Assert.Null(Text("en").InlineName("sleep.unknownField"));
        Assert.Null(Text("en").InlineName("not a key"));
    }

    // ---------------------------------------------------------------- hint cards

    [Fact]
    public async Task A_pair_offers_both_features_in_the_details_and_hiding_stores_at_once_and_leaves_an_undo_line()
    {
        var cut = RenderView(RunOf(Five()));
        cut.FindAll(".hint__toggle")[0].Click();

        var buttons = cut.FindAll(".hint__hide button");
        Assert.Equal("Not relevant for you?", cut.Find(".hint__hide p").TextContent);
        Assert.Equal(["Hide sleep quality", "Hide exertion"], buttons.Select(b => b.TextContent.Trim()));

        await cut.InvokeAsync(() => buttons[1].Click());

        Assert.Equal(["strain.overall"], Stored);
        // The pair and the single hint with exertion are gone; nothing moved into their place except the undo line.
        Assert.Equal(["Possible connection: little sleep according to Health Connect", "Possible connection: alcohol",
            "Possible connection: high resting heart rate"], cut.FindAll(".hint h2").Select(h => h.TextContent));
        var undo = cut.Find(".hidden-undo");
        Assert.Equal("status", undo.GetAttribute("role"));
        Assert.Equal("“Exertion” hidden, also in 1 more hint", undo.QuerySelector("p")!.TextContent);
        Assert.Equal("Undo", undo.QuerySelector("button")!.TextContent);
        Assert.Single(Focused());
        Assert.Empty(cut.FindAll(".analysis-more"));
    }

    [Fact]
    public async Task A_slow_save_renders_before_the_undo_line_exists_and_the_focus_waits_for_it()
    {
        await SettingsService.EnsureLoadedAsync();
        var cut = RenderView(RunOf(Five()));
        cut.FindAll(".hint__toggle")[0].Click();
        var gate = new TaskCompletionSource();
        Repository.WriteGate = gate.Task;

        var click = cut.InvokeAsync(() => cut.FindAll(".hint__hide button")[1].Click());

        Assert.Empty(cut.FindAll(".hidden-undo"));
        Assert.Empty(Focused());

        gate.SetResult();
        await click;
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".hidden-undo")));
        cut.WaitForAssertion(() => Assert.Single(Focused()));

        gate = new TaskCompletionSource();
        Repository.WriteGate = gate.Task;
        var undo = cut.InvokeAsync(() => cut.Find(".hidden-undo button").Click());
        gate.SetResult();
        await undo;
        cut.WaitForAssertion(() => Assert.Equal(2, Focused().Count()));
    }

    [Fact]
    public async Task A_focus_the_browser_refuses_does_not_break_the_page()
    {
        // Like a run in the DevHost: the element was gone again when the focus arrived.
        JSInterop.SetupVoid(i => i.Identifier.EndsWith("focus", StringComparison.Ordinal))
            .SetException(new Microsoft.JSInterop.JSException("Unable to focus an invalid element."));
        var cut = RenderView(RunOf(Five()));
        cut.FindAll(".hint__toggle")[0].Click();

        await cut.InvokeAsync(() => cut.FindAll(".hint__hide button")[0].Click());
        await cut.InvokeAsync(() => cut.Find(".hidden-undo button").Click());

        Assert.Empty(Stored);
        Assert.Equal(3, cut.FindAll(".hint").Count);
        Assert.Equal(2, Focused().Count());
    }

    [Fact]
    public async Task Undo_shows_the_card_again_and_moves_the_focus_back_to_it()
    {
        var cut = RenderView(RunOf(Five()));
        cut.FindAll(".hint__toggle")[2].Click();
        await cut.InvokeAsync(() => cut.Find(".hint__hide button").Click());
        Assert.Equal("“Sleep according to Health Connect” hidden", cut.Find(".hidden-undo p").TextContent);
        Assert.Equal(3, cut.FindAll(".hint").Count); // the fourth card is now among the open three

        await cut.InvokeAsync(() => cut.Find(".hidden-undo button").Click());

        Assert.Empty(Stored);
        Assert.Empty(cut.FindAll(".hidden-undo"));
        Assert.Equal("-1", cut.FindAll(".hint")[2].GetAttribute("tabindex"));
        Assert.Equal(2, Focused().Count()); // the undo button, then the card
    }

    [Fact]
    public async Task With_every_hint_hidden_the_page_says_so_without_the_footnote_and_offers_the_list()
    {
        await HideAsync("strain.overall", "hc.sleep", "nutrition.tags:alcohol", "hc.restingHeartRate");

        var cut = RenderView(RunOf(Five()));

        Assert.Empty(cut.FindAll(".hint"));
        Assert.Empty(cut.FindAll(".analysis-footnote"));
        Assert.Equal("No visible hints", cut.Find(".analysis-empty__title").TextContent);
        Assert.Equal("All 5 hints concern features you have hidden.", cut.Find(".analysis-empty .muted").TextContent);
        Assert.Equal("Hidden features (4)", cut.Find(".hidden-features__toggle").TextContent.Trim());
        Assert.Empty(cut.FindAll(".hidden-features__body"));

        await cut.InvokeAsync(() => cut.Find(".analysis-empty .button").Click());

        Assert.Equal("true", cut.Find(".hidden-features__toggle").GetAttribute("aria-expanded"));
        Assert.NotNull(cut.Find(".hidden-features__body"));
        Assert.Single(Focused());
    }

    [Fact]
    public async Task More_hints_counts_only_the_visible_ones()
    {
        await HideAsync("nutrition.tags:alcohol");

        var cut = RenderView(RunOf(Five()));

        Assert.Equal(3, cut.FindAll(".hint").Count);
        Assert.Equal("More hints (1)", cut.Find(".analysis-more").TextContent.Trim());
        Assert.NotNull(cut.Find(".analysis-footnote"));
    }

    // ---------------------------------------------------------------- hidden list

    [Fact]
    public async Task The_list_names_every_stored_key_sorted_with_unnamed_ones_numbered_at_the_end()
    {
        await HideAsync("strain.overall", "medication.items:" + OwnTagId, "hc.steps", "nutrition.tags:" + OwnTagId, "cycle.menstruating:yes");

        var cut = RenderView(RunOf(Five()));
        cut.Find(".hidden-features__toggle").Click();

        Assert.Equal("They appear neither in hints nor in the crash review. They are still analysed.",
            cut.Find(".hidden-features__body > p").TextContent);
        Assert.Equal(["Exertion", "Period", "Steps", "Entry without a name 1", "Entry without a name 2"],
            cut.FindAll(".hidden-features li span").Select(s => s.TextContent));
        var labels = cut.FindAll(".hidden-features li button").Select(b => b.GetAttribute("aria-label")).ToList();
        Assert.Equal(["Show exertion", "Show period", "Show steps", "Show entry without a name 1", "Show entry without a name 2"], labels);
        Assert.All(cut.FindAll(".hidden-features li button"), b => Assert.Equal("Show", b.TextContent));
    }

    [Fact]
    public async Task Show_in_the_list_brings_the_hints_back_and_removes_the_undo_line()
    {
        var cut = RenderView(RunOf(Five()));
        cut.FindAll(".hint__toggle")[1].Click();
        await cut.InvokeAsync(() => cut.Find(".hint__hide button").Click());
        Assert.Single(cut.FindAll(".hidden-undo"));

        cut.Find(".hidden-features__toggle").Click();
        await cut.InvokeAsync(() => cut.Find(".hidden-features li button").Click());

        Assert.Empty(Stored);
        Assert.Empty(cut.FindAll(".hidden-undo"));
        Assert.Empty(cut.FindAll(".hidden-features"));
        Assert.Equal(3, cut.FindAll(".hint").Count);
    }

    [Fact]
    public async Task The_list_is_there_also_while_hints_are_locked()
    {
        await HideAsync("hc.steps");
        var locked = new AnalysisRun(new AnalysisResult(new AnalysisProgress(10, 1), 0, [], [], []), [], true,
            new AnalysisRunStats(0, 0, 0, 0, 0, 0, 0, 0, 0));

        var cut = RenderView(locked);

        Assert.Equal("Hidden features (1)", cut.Find(".hidden-features__toggle").TextContent.Trim());
    }

    // ---------------------------------------------------------------- crash review

    private IRenderedComponent<AnalysisView> RenderWithReview(CrashReview review)
    {
        var item = Item(review);
        var cut = RenderView(RunOf(Five(), [item]), [item]);
        cut.Find(".review-crash").Click();
        return cut;
    }

    [Fact]
    public async Task Adjust_shows_an_eye_per_line_whose_label_changes_without_toggle_state_and_announces_the_change()
    {
        var cut = RenderWithReview(Review("strain.overall", "sleep.quality"));
        Assert.Empty(cut.FindAll(".review__hide"));

        cut.Find(".review__adjust button").Click();
        Assert.Equal("Done", cut.Find(".review__adjust button").TextContent);
        var eyes = cut.FindAll(".review__hide");
        Assert.Equal(["Hide exertion", "Hide sleep quality", "Hide nausea"], eyes.Select(e => e.GetAttribute("aria-label")));
        Assert.All(eyes, e => Assert.False(e.HasAttribute("aria-pressed")));
        Assert.Equal("polite", cut.Find(".review__announce").GetAttribute("aria-live"));
        Assert.Equal("", cut.Find(".review__announce").TextContent);

        await cut.InvokeAsync(() => cut.FindAll(".review__hide")[0].Click());

        Assert.Equal(["strain.overall"], Stored);
        var row = cut.FindAll(".review__row")[0];
        Assert.Contains("review__row--off", row.ClassList);
        Assert.Equal("Show exertion", row.QuerySelector(".review__hide")!.GetAttribute("aria-label"));
        Assert.False(row.QuerySelector(".review__hide")!.HasAttribute("aria-pressed"));
        Assert.Equal("“Exertion” hidden", cut.Find(".review__announce").TextContent);

        await cut.InvokeAsync(() => cut.FindAll(".review__hide")[0].Click());

        Assert.Empty(Stored);
        Assert.Equal("Hide exertion", cut.FindAll(".review__hide")[0].GetAttribute("aria-label"));
        Assert.Equal("“Exertion” shown", cut.Find(".review__announce").TextContent);
    }

    [Fact]
    public async Task A_line_hidden_while_adjusting_stays_dimmed_until_done_also_for_new_features()
    {
        var cut = RenderWithReview(Review("strain.overall", "sleep.quality"));
        cut.Find(".review__adjust button").Click();

        Assert.Equal("New in these days (not logged in the 90 days before):", cut.Find(".review__new-intro").TextContent);
        await cut.InvokeAsync(() => cut.FindAll(".review__hide")[1].Click());
        await cut.InvokeAsync(() => cut.Find(".review__new-list .review__hide").Click());

        Assert.Equal(2, cut.FindAll(".review__row").Count);
        Assert.Contains("review__row--off", cut.Find(".review__new-list li").ClassList);
        Assert.Equal("Show nausea", cut.Find(".review__new-list .review__hide").GetAttribute("aria-label"));

        cut.Find(".review__adjust button").Click();

        Assert.Equal(["Exertion"], cut.FindAll(".review__name").Select(n => n.TextContent));
        Assert.Empty(cut.FindAll(".review__new"));
        Assert.Equal(["sleep.quality", "symptoms.items:nausea"], Stored);
        Assert.Equal("Adjust", cut.Find(".review__adjust button").TextContent);
    }

    [Fact]
    public async Task A_review_with_every_line_hidden_has_its_own_sentence()
    {
        await HideAsync("strain.overall", "symptoms.items:nausea");

        var cut = RenderWithReview(Review("strain.overall"));

        Assert.Equal("All values outside the usual range concern hidden features.", cut.Find(".review__empty").TextContent);
        Assert.Equal("Based on 61 days analysed", cut.Find(".review__basis").TextContent);
        Assert.Empty(cut.FindAll(".review__rows"));
    }

    [Fact]
    public async Task Hiding_in_the_review_hides_the_feature_in_the_hints_too()
    {
        var cut = RenderWithReview(Review("hc.restingHeartRate"));
        cut.Find(".analysis-more").Click();
        Assert.Equal(5, cut.FindAll(".hint").Count);

        cut.Find(".review__adjust button").Click();
        await cut.InvokeAsync(() => cut.Find(".review__hide").Click());

        Assert.Equal(4, cut.FindAll(".hint").Count);
        Assert.DoesNotContain(cut.FindAll(".hint h2"), h => h.TextContent.Contains("resting heart rate", StringComparison.Ordinal));
    }

    [Fact]
    public void The_review_without_adjust_shows_no_eyes_and_no_live_region()
    {
        var cut = Render<CrashReviewView>(p => p.Add(v => v.Review, Review("strain.overall")).Add(v => v.Text, Text("en")));

        Assert.Empty(cut.FindAll(".review__adjust"));
        Assert.Empty(cut.FindAll(".review__announce"));
    }

    private static HashSet<string> Keys(string culture)
    {
        var resources = new ResourceManager(typeof(Strings).FullName!, typeof(Strings).Assembly);
        var set = resources.GetResourceSet(culture == "en" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture),
            createIfNotExists: true, tryParents: false)!;
        return set.Cast<DictionaryEntry>().Select(e => (string)e.Key).ToHashSet();
    }
}
