using AngleSharp.Dom;
using Bunit;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Components;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

public class PainCardTests : UiTestContext
{
    private static readonly DateOnly Today = new(2026, 10, 28);
    private static readonly TimeSpan SaveTimeout = TimeSpan.FromSeconds(5);

    private async Task<IRenderedComponent<Home>> RenderPainAsync(DetailLevel level)
    {
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = m.Module == ModuleId.Pain, DetailLevel = level })
            .ToList());
        var cut = Render<Home>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".card")));
        return cut;
    }

    private static IElement Card(IRenderedComponent<Home> cut) => cut.Find("section.card");

    private static void Tap(IRenderedComponent<Home> cut, string regionId) =>
        cut.Find($".body-map__hit[data-region={regionId}]").Click();

    private static void Eventually(IRenderedComponent<Home> cut, Action assertion) =>
        cut.WaitForSaved(assertion, SaveTimeout);

    private PainPayload? Stored() =>
        EntryRepository.Entries.Values.SingleOrDefault(e => e.Module == ModuleId.Pain && e.Day == Today)?.Payload as PainPayload;

    private void Seed(PainPayload payload)
    {
        var entry = Entry.Create(Today, payload, Clock);
        EntryRepository.Entries[entry.Id] = entry;
    }

    [Fact]
    public async Task Only_the_first_region_moves_the_page()
    {
        var map = JSInterop.SetupModule("./_content/Neapnote.Ui/js/bodymap.js");
        map.Mode = JSRuntimeMode.Loose;
        var cut = await RenderPainAsync(DetailLevel.Minimal);

        Tap(cut, "kneeLeft");
        Tap(cut, "kneeRight");

        var call = Assert.Single(map.Invocations["reveal"]);
        Assert.Equal(["kneeLeft"], Assert.IsAssignableFrom<IReadOnlyList<string>>(call.Arguments[1]));
    }

    [Fact]
    public async Task A_new_selection_after_done_moves_the_page_again()
    {
        var map = JSInterop.SetupModule("./_content/Neapnote.Ui/js/bodymap.js");
        map.Mode = JSRuntimeMode.Loose;
        var cut = await RenderPainAsync(DetailLevel.Minimal);

        Tap(cut, "kneeLeft");
        cut.Find(".pain-editor__done").Click();
        Tap(cut, "head");

        Assert.Equal(2, map.Invocations["reveal"].Count);
    }

    [Fact]
    public async Task Minimal_needs_two_taps_region_then_intensity()
    {
        var cut = await RenderPainAsync(DetailLevel.Minimal);

        Tap(cut, "kneeLeft");
        cut.FindAll(".pain-editor .intensity-buttons [role=radio]")[1].Click();

        Eventually(cut, () =>
        {
            var region = Assert.Single(Stored()!.Regions!);
            Assert.Equal(("kneeLeft", (int?)Intensity.Moderate), (region.RegionId, region.Intensity));
        });
        Assert.Empty(cut.FindAll(".pain-editor .tag-picker"));
        Assert.Equal("--level: 6", Region(cut, "kneeLeft").GetAttribute("style"));
        Assert.Equal("Left knee, Moderate", cut.Find(".body-map__hit[data-region=kneeLeft]").GetAttribute("aria-label"));
        Assert.NotNull(cut.Find(".intensity-legend"));
        Assert.Equal("Left knee Moderate", Normalize(cut.Find(".pain-summary__item").TextContent));
    }

    [Fact]
    public async Task Standard_offers_a_slider_and_kinds_of_pain()
    {
        var cut = await RenderPainAsync(DetailLevel.Standard);

        Assert.Empty(cut.FindAll(".body-map__hit[data-region=lowerBack]"));

        cut.FindAll(".pain-card__views [role=radio]")[1].Click();
        Tap(cut, "lowerBack");
        cut.Find(".pain-editor input[type=range]").Input(7);
        cut.FindAll(".pain-editor .tag-chip").Single(c => c.TextContent == "Dull").Click();

        Eventually(cut, () =>
        {
            var region = Assert.Single(Stored()!.Regions!);
            Assert.Equal(7, region.Intensity);
            Assert.Equal(["dull"], region.Kinds);
        });
        Assert.Equal("--level: 7", Region(cut, "lowerBack").GetAttribute("style"));
        Assert.Equal("Lower back Intensity 7 · Dull", Normalize(cut.Find(".pain-summary__item").TextContent));
    }

    [Fact]
    public async Task A_new_region_is_saved_without_intensity()
    {
        var cut = await RenderPainAsync(DetailLevel.Minimal);

        Tap(cut, "head");

        Eventually(cut, () => Assert.Null(Assert.Single(Stored()!.Regions!).Intensity));
        Assert.Contains("body-map__region--unrated", Region(cut, "head").ClassName);
        Assert.Equal("Head", cut.Find(".pain-editor__name").TextContent);
    }

    [Fact]
    public async Task Further_taps_join_the_selection_and_take_its_value()
    {
        var cut = await RenderPainAsync(DetailLevel.Minimal);

        Tap(cut, "handRight");
        cut.FindAll(".pain-editor .intensity-buttons [role=radio]")[2].Click();
        Eventually(cut, () => Assert.Contains("Saved", Card(cut).TextContent));
        Tap(cut, "forearmRight");
        Eventually(cut, () => Assert.Equal("2 places", cut.Find(".pain-editor__name").TextContent));

        Eventually(cut, () => Assert.Equal(2, Stored()!.Regions!.Count));
        Eventually(cut, () => Assert.Contains("Saved", Card(cut).TextContent));
        Assert.All(Stored()!.Regions!, r => Assert.Equal(Intensity.Severe, r.Intensity));

        cut.FindAll(".pain-editor .intensity-buttons [role=radio]")[0].Click();
        Eventually(cut, () => Assert.All(Stored()!.Regions!, r => Assert.Equal(Intensity.Mild, r.Intensity)));
    }

    [Fact]
    public async Task Tapping_a_selected_region_takes_it_out_without_removing_it()
    {
        var cut = await RenderPainAsync(DetailLevel.Minimal);

        Tap(cut, "handRight");
        Tap(cut, "footLeft");
        Tap(cut, "handRight");
        Eventually(cut, () => Assert.Equal("Left foot", cut.Find(".pain-editor__name").TextContent));

        Tap(cut, "footLeft");
        Eventually(cut, () => Assert.Empty(cut.FindAll(".pain-editor")));
        Assert.Equal(2, cut.FindAll(".pain-summary__item").Count);
        Assert.Equal("true", cut.Find(".body-map__hit[data-region=handRight]").GetAttribute("aria-pressed"));
    }

    [Fact]
    public async Task A_whole_leg_takes_three_taps_and_is_summarized_as_one_line()
    {
        var cut = await RenderPainAsync(DetailLevel.Minimal);

        Tap(cut, "footRight");
        cut.FindAll(".pain-editor__area").Single(b => b.TextContent.Trim() == "Whole area: Right leg").Click();
        cut.FindAll(".pain-editor .intensity-buttons [role=radio]")[2].Click();

        Eventually(cut, () =>
        {
            var regions = Stored()!.Regions!;
            Assert.Equal(["hipRight", "thighRight", "kneeRight", "lowerLegRight", "footRight"], regions.Select(r => r.RegionId));
            Assert.All(regions, r => Assert.Equal(Intensity.Severe, r.Intensity));
        });
        Assert.Equal("Right leg", cut.Find(".pain-editor__name").TextContent);
        Assert.Empty(cut.FindAll(".pain-editor__area"));
        Assert.Equal("Right leg Severe", Normalize(cut.Find(".pain-summary__item").TextContent));
    }

    [Fact]
    public async Task A_drawn_rectangle_selects_its_regions_for_one_value()
    {
        var cut = await RenderPainAsync(DetailLevel.Minimal);
        var map = cut.FindComponent<BodyMap>();

        await cut.InvokeAsync(() => map.Instance.OnAreaSelected(95, 10, 145, 130));
        Assert.Equal("3 places", cut.Find(".pain-editor__name").TextContent);
        cut.FindAll(".pain-editor .intensity-buttons [role=radio]")[1].Click();

        Eventually(cut, () =>
        {
            var regions = Stored()!.Regions!;
            Assert.Equal(["head", "neck", "chest"], regions.Select(r => r.RegionId));
            Assert.All(regions, r => Assert.Equal(Intensity.Moderate, r.Intensity));
        });
    }

    [Fact]
    public async Task Removing_a_selection_removes_all_its_regions()
    {
        var cut = await RenderPainAsync(DetailLevel.Minimal);
        Tap(cut, "chest");
        Tap(cut, "abdomen");
        Tap(cut, "head");
        Tap(cut, "head");
        Eventually(cut, () => Assert.Contains("Saved", Card(cut).TextContent));

        cut.Find(".pain-editor button[aria-label=Remove]").Click();

        // The head was taken out of the selection again, so it stays.
        Eventually(cut, () => Assert.Equal("head", Assert.Single(Stored()!.Regions!).RegionId));
    }

    [Fact]
    public async Task Removing_the_last_region_deletes_the_entry()
    {
        var cut = await RenderPainAsync(DetailLevel.Minimal);
        Tap(cut, "chest");
        Eventually(cut, () => Assert.Contains("Saved", Card(cut).TextContent));

        cut.Find(".pain-editor button[aria-label=Remove]").Click();

        Eventually(cut, () => Assert.Null(Stored()));
        Assert.Empty(cut.FindAll(".pain-editor"));
        Assert.NotNull(cut.Find(".pain-card__hint"));
    }

    [Fact]
    public async Task Done_closes_the_editor_and_the_summary_reopens_it()
    {
        var cut = await RenderPainAsync(DetailLevel.Minimal);
        Tap(cut, "neck");

        cut.Find(".pain-editor__done").Click();
        Assert.Empty(cut.FindAll(".pain-editor"));

        cut.Find(".pain-summary__item").Click();
        Assert.Equal("Neck", cut.Find(".pain-editor__name").TextContent);
    }

    [Fact]
    public async Task The_list_selects_the_same_regions_and_is_remembered()
    {
        var cut = await RenderPainAsync(DetailLevel.Minimal);

        cut.FindAll(".pain-card__views [role=radio]")[2].Click();
        Assert.Equal(PainMapView.List, Settings.Current.Preferences.PainMapView);
        Assert.Empty(cut.FindAll(".body-map"));

        var rows = cut.FindAll(".region-list__row");
        Assert.Equal(17, rows.Count);
        Assert.Equal(27, cut.FindAll(".region-list__button").Count);

        var left = cut.Find(".region-list__button[data-region=elbowLeft]");
        Assert.Equal("Left", left.TextContent);
        Assert.Equal("Left elbow", left.GetAttribute("aria-label"));
        left.Click();

        Eventually(cut, () => Assert.Equal("elbowLeft", Assert.Single(Stored()!.Regions!).RegionId));
        Assert.Equal("true", cut.Find(".region-list__button[data-region=elbowLeft]").GetAttribute("aria-pressed"));
        Assert.Equal("Left elbow", cut.Find(".pain-editor__name").TextContent);
    }

    [Fact]
    public async Task A_stored_entry_shows_colors_and_a_summary_in_head_to_toe_order()
    {
        Seed(new PainPayload
        {
            Regions =
            [
                new PainRegion { RegionId = "head", Intensity = 9 },
                new PainRegion { RegionId = "kneeRight", Intensity = 2, Kinds = ["joint"] },
            ],
        });

        var cut = await RenderPainAsync(DetailLevel.Standard);

        Assert.Equal("--level: 9", Region(cut, "head").GetAttribute("style"));
        Assert.Equal("--level: 2", Region(cut, "kneeRight").GetAttribute("style"));
        Assert.Equal(["Head Intensity 9", "Right knee Intensity 2 · Joint"],
            cut.FindAll(".pain-summary__item").Select(i => Normalize(i.TextContent)));
        Assert.Empty(cut.FindAll(".pain-editor"));
    }

    [Fact]
    public async Task Only_kinds_of_pain_that_fit_the_region_are_offered()
    {
        var cut = await RenderPainAsync(DetailLevel.Standard);
        string[] Kinds() => cut.FindAll(".pain-editor .tag-chip").Select(c => c.TextContent).ToArray();

        Tap(cut, "abdomen");
        Assert.DoesNotContain("Headache", Kinds());
        Assert.DoesNotContain("Joint", Kinds());
        Assert.Contains("Muscle", Kinds());

        Tap(cut, "head");
        Assert.Contains("Headache", Kinds());
        cut.Find(".pain-editor__done").Click();

        Tap(cut, "footLeft");
        Assert.Equal(["Burning", "Stabbing", "Dull", "Muscle", "Joint", "Tingling"], Kinds());
    }

    [Fact]
    public async Task An_own_kind_of_pain_is_created_and_selected()
    {
        var cut = await RenderPainAsync(DetailLevel.Standard);
        Tap(cut, "abdomen");

        cut.FindAll(".pain-editor button").Single(b => b.TextContent == "+ Own type of pain").Click();
        cut.Find(".pain-editor dialog input[type=text]").Input("Cramping");
        cut.Find(".pain-editor dialog form").Submit();

        var tag = Assert.Single(Settings.Current.CustomTagsFor(ModuleId.Pain, "kinds"));
        Eventually(cut, () => Assert.Equal([tag.Id], Assert.Single(Stored()!.Regions!).Kinds));
    }

    [Fact]
    public async Task A_hidden_kind_is_not_offered_but_a_set_one_stays_visible_and_in_the_summary()
    {
        Seed(new PainPayload { Regions = [new PainRegion { RegionId = "kneeLeft", Intensity = 5, Kinds = ["dull"] }] });
        var cut = await RenderPainAsync(DetailLevel.Standard);
        await Settings.SetTagHiddenAsync(ModuleId.Pain, "kinds", "dull", true);
        string[] Kinds() => cut.FindAll(".pain-editor .tag-chip").Select(c => c.TextContent).ToArray();
        Assert.Equal("Left knee Intensity 5 · Dull", Normalize(cut.Find(".pain-summary__item").TextContent));

        Tap(cut, "abdomen");
        Assert.DoesNotContain("Dull", Kinds());
        cut.Find(".pain-editor__done").Click();

        Tap(cut, "kneeLeft");
        var chip = () => cut.FindAll(".pain-editor .tag-chip").Single(c => c.TextContent == "Dull");
        Assert.Equal("true", chip().GetAttribute("aria-pressed"));
        chip().Click();

        Assert.Equal("false", chip().GetAttribute("aria-pressed"));
        Eventually(cut, () => Assert.Empty(Stored()!.Regions!.Single(r => r.RegionId == "kneeLeft").Kinds ?? []));
    }

    [Fact]
    public async Task A_new_kind_named_like_a_hidden_one_shows_it_again_and_sets_it()
    {
        var cut = await RenderPainAsync(DetailLevel.Standard);
        await Settings.SetTagHiddenAsync(ModuleId.Pain, "kinds", "dull", true);
        Tap(cut, "abdomen");

        cut.FindAll(".pain-editor button").Single(b => b.TextContent == "+ Own type of pain").Click();
        cut.Find(".pain-editor dialog input[type=text]").Input("dull");
        cut.Find(".pain-editor dialog form").Submit();
        Assert.Contains("is hidden", cut.Find(".pain-editor [role=alert]").TextContent);
        cut.FindAll(".pain-editor button").Single(b => b.TextContent == "Show and select").Click();

        Assert.False(Settings.Current.IsTagHidden(ModuleId.Pain, "kinds", "dull"));
        Assert.Empty(Settings.Current.CustomTags);
        Eventually(cut, () => Assert.Equal(["dull"], Assert.Single(Stored()!.Regions!).Kinds));
    }

    private static IElement Region(IRenderedComponent<Home> cut, string id) =>
        cut.Find($".body-map__region[data-region={id}]");

    private static string Normalize(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [Fact]
    public async Task A_long_summary_folds_after_three_lines_and_keeps_the_places_being_edited()
    {
        Seed(new PainPayload
        {
            Regions =
            [
                new PainRegion { RegionId = "head", Intensity = 3 },
                new PainRegion { RegionId = "chest", Intensity = 3 },
                new PainRegion { RegionId = "abdomen", Intensity = 6 },
                new PainRegion { RegionId = "lowerBack", Intensity = 9 },
                new PainRegion { RegionId = "kneeLeft", Intensity = 6 },
            ],
        });
        var cut = await RenderPainAsync(DetailLevel.Minimal);
        var items = () => cut.FindAll(".pain-summary__item");
        var toggle = () => cut.Find(".pain-summary__more");

        Assert.Equal(3, items().Count);
        Assert.Equal("Show all (2)", toggle().TextContent.Trim());

        toggle().Click();
        Assert.Equal(5, items().Count);
        Assert.Equal("Show less", toggle().TextContent.Trim());

        toggle().Click();
        Tap(cut, "kneeLeft");
        Assert.Equal(4, items().Count);
    }

    [Fact]
    public async Task A_short_summary_has_no_fold_button()
    {
        Seed(new PainPayload { Regions = [new PainRegion { RegionId = "head", Intensity = 3 }] });
        var cut = await RenderPainAsync(DetailLevel.Minimal);

        Assert.Empty(cut.FindAll(".pain-summary__more"));
    }
}
