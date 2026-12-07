using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.CheckIn;

public class PainEditsTests
{
    private static readonly string[] LegLeft = ["hipLeft", "thighLeft", "kneeLeft", "lowerLegLeft", "footLeft"];

    private static string[] Ids(PainPayload payload) => payload.Regions!.Select(r => r.RegionId).ToArray();

    [Fact]
    public void Added_regions_have_no_intensity_and_stay_in_head_to_toe_order()
    {
        var payload = PainEdits.Add(PainEdits.Add(PainEdits.Add(new PainPayload(), ["kneeLeft"]), ["head"]), ["lowerBack"]);

        Assert.Equal(["head", "lowerBack", "kneeLeft"], Ids(payload));
        Assert.All(payload.Regions!, r => Assert.Null(r.Intensity));
        Assert.Empty(payload.GetInvalidFields());
    }

    [Fact]
    public void Regions_joining_a_selection_take_its_values_and_existing_ones_keep_theirs()
    {
        var payload = PainEdits.SetIntensity(PainEdits.Add(new PainPayload(), ["kneeLeft"]), ["kneeLeft"], 3);

        payload = PainEdits.Add(payload, LegLeft, 8, ["dull"]);

        Assert.Equal(LegLeft, Ids(payload));
        Assert.Equal(3, PainEdits.Find(payload, "kneeLeft")!.Intensity);
        Assert.Null(PainEdits.Find(payload, "kneeLeft")!.Kinds);
        Assert.Equal(8, PainEdits.Find(payload, "footLeft")!.Intensity);
        Assert.Equal(["dull"], PainEdits.Find(payload, "footLeft")!.Kinds);
    }

    [Fact]
    public void Adding_regions_that_are_there_returns_the_same_payload()
    {
        var payload = PainEdits.SetIntensity(PainEdits.Add(new PainPayload(), ["neck"]), ["neck"], 6);

        Assert.Same(payload, PainEdits.Add(payload, ["neck"]));
    }

    [Fact]
    public void Unknown_regions_are_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PainEdits.Add(new PainPayload(), ["toe"]));
    }

    [Fact]
    public void Intensity_is_set_for_the_whole_selection_only()
    {
        var payload = PainEdits.Add(new PainPayload(), ["head", "neck", "chest"]);

        payload = PainEdits.SetIntensity(payload, ["neck", "chest"], 9);

        Assert.Null(PainEdits.Find(payload, "head")!.Intensity);
        Assert.Equal(9, PainEdits.CommonIntensity(payload, ["neck", "chest"]));
        Assert.Null(PainEdits.CommonIntensity(payload, ["head", "neck"]));

        payload = PainEdits.SetIntensity(payload, ["neck"], null);
        Assert.Null(PainEdits.Find(payload, "neck")!.Intensity);
    }

    [Fact]
    public void A_kind_is_added_to_all_unless_all_have_it_and_an_empty_list_is_dropped()
    {
        var payload = PainEdits.Add(new PainPayload(), ["kneeLeft", "kneeRight"]);
        payload = PainEdits.ToggleKind(payload, ["kneeLeft"], "joint");

        payload = PainEdits.ToggleKind(payload, ["kneeLeft", "kneeRight"], "joint");
        Assert.Equal(["joint"], PainEdits.CommonKinds(payload, ["kneeLeft", "kneeRight"]));

        payload = PainEdits.ToggleKind(payload, ["kneeLeft", "kneeRight"], "joint");
        Assert.Null(PainEdits.Find(payload, "kneeLeft")!.Kinds);
        Assert.Null(PainEdits.Find(payload, "kneeRight")!.Kinds);
        Assert.Empty(PainEdits.CommonKinds(payload, ["kneeLeft", "kneeRight"]));
    }

    [Fact]
    public void Common_kinds_are_those_every_region_has()
    {
        var payload = PainEdits.Add(new PainPayload(), ["hipLeft"], kinds: ["dull", "joint"]);
        payload = PainEdits.Add(payload, ["hipRight"], kinds: ["joint"]);

        Assert.Equal(["joint"], PainEdits.CommonKinds(payload, ["hipLeft", "hipRight"]));
        Assert.Empty(PainEdits.CommonKinds(payload, ["hipLeft", "head"]));
    }

    [Fact]
    public void A_kind_is_set_only_where_it_fits_in_a_mixed_selection()
    {
        string[] selection = ["head", "neck", "chest"];
        var payload = PainEdits.Add(new PainPayload(), selection);

        payload = PainEdits.ToggleKind(payload, selection, "headache");
        payload = PainEdits.ToggleKind(payload, selection, "stabbing");

        Assert.Equal(["headache", "stabbing"], PainEdits.Find(payload, "head")!.Kinds);
        Assert.Equal(["stabbing"], PainEdits.Find(payload, "neck")!.Kinds);
        Assert.Equal(["headache", "stabbing"], PainEdits.CommonKinds(payload, selection));
        Assert.Empty(payload.GetInvalidFields());

        payload = PainEdits.ToggleKind(payload, selection, "headache");
        Assert.Equal(["stabbing"], PainEdits.Find(payload, "head")!.Kinds);
    }

    [Fact]
    public void Regions_joining_a_selection_take_only_the_kinds_that_fit_them()
    {
        var payload = PainEdits.Add(new PainPayload(), ["head"], 7, ["headache", "dull"]);

        payload = PainEdits.Add(payload, ["neck"], 7, PainEdits.CommonKinds(payload, ["head"]));

        Assert.Equal(["dull"], PainEdits.Find(payload, "neck")!.Kinds);
        Assert.Empty(payload.GetInvalidFields());
    }

    [Fact]
    public void Only_kinds_that_fit_a_selected_region_are_offered()
    {
        Assert.False(PainEdits.FitsAny("headache", ["footLeft", "abdomen"]));
        Assert.False(PainEdits.FitsAny("joint", ["abdomen", "chest"]));
        Assert.True(PainEdits.FitsAny("headache", ["chest", "head"]));
    }

    [Fact]
    public void Removing_the_selection_and_then_the_rest_empties_the_payload()
    {
        var payload = PainEdits.Add(new PainPayload(), ["chest", "abdomen"]);

        payload = PainEdits.Remove(payload, ["chest"]);
        Assert.Equal(["abdomen"], Ids(payload));

        payload = PainEdits.Remove(payload, ["abdomen"]);
        Assert.True(payload.IsEmpty());
    }

    [Fact]
    public void A_whole_area_with_one_value_is_summarized_as_one_line()
    {
        var payload = PainEdits.Add(new PainPayload(), LegLeft, 9, ["dull"]);
        payload = PainEdits.Add(payload, ["head", "handRight"], 3);

        var groups = PainEdits.Summarize(payload);

        Assert.Equal([null, null, "legLeft"], groups.Select(g => g.Area?.Id));
        Assert.Equal(["head", "handRight", "legLeft"], groups.Select(g => g.Area?.Id ?? g.Regions[0].RegionId));
        Assert.Equal(5, groups[2].Regions.Count);
    }

    [Fact]
    public void An_area_with_different_values_or_a_missing_region_stays_split()
    {
        var payload = PainEdits.Add(new PainPayload(), LegLeft, 9);
        payload = PainEdits.SetIntensity(payload, ["footLeft"], 6);
        payload = PainEdits.Add(payload, ["upperBack"], 4);

        var groups = PainEdits.Summarize(payload);

        Assert.All(groups, g => Assert.Null(g.Area));
        Assert.Equal(6, groups.Count);
        Assert.Equal("upperBack", groups[0].Regions[0].RegionId);
    }

    [Fact]
    public void Kinds_in_another_order_count_as_the_same_value()
    {
        var payload = PainEdits.Add(new PainPayload(), ["upperBack"], 5, ["dull", "muscle"]);
        payload = PainEdits.Add(payload, ["lowerBack"], 5, ["muscle", "dull"]);

        var group = Assert.Single(PainEdits.Summarize(payload));

        Assert.Equal("back", group.Area!.Id);
    }

    [Fact]
    public void Areas_contain_known_regions_in_head_to_toe_order()
    {
        Assert.All(BodyRegions.Areas, a =>
        {
            Assert.All(a.RegionIds, id => Assert.True(BodyRegions.IsKnown(id), id));
            Assert.Equal(a.RegionIds, PainEdits.Ordered(a.RegionIds.Select(id => new PainRegion { RegionId = id })).Select(r => r.RegionId));
        });
        Assert.Equal(["legLeft"], BodyRegions.AreasOf("kneeLeft").Select(a => a.Id));
        Assert.Empty(BodyRegions.AreasOf("head"));
    }
}
