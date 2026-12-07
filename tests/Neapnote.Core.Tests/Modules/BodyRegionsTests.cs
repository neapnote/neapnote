using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Modules;

public class BodyRegionsTests
{
    [Fact]
    public void Region_ids_are_unique_camel_case_and_valid_built_in_ids()
    {
        var ids = BodyRegions.All.Select(r => r.Id).ToList();

        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.All(ids, id => Assert.True(TagIds.IsBuiltIn(id), id));
    }

    // The ids are persisted. This list may only grow; changing or removing an id breaks stored entries.
    [Fact]
    public void Region_ids_are_stable()
    {
        string[] expected =
        [
            "head", "backOfHead", "neck", "chest", "upperBack", "abdomen", "lowerBack",
            "shoulderLeft", "shoulderRight", "upperArmLeft", "upperArmRight", "elbowLeft", "elbowRight",
            "forearmLeft", "forearmRight", "handLeft", "handRight",
            "hipLeft", "hipRight", "thighLeft", "thighRight", "kneeLeft", "kneeRight",
            "lowerLegLeft", "lowerLegRight", "footLeft", "footRight",
        ];

        Assert.Equal(expected, BodyRegions.All.Select(r => r.Id));
    }

    [Fact]
    public void Sided_regions_come_in_pairs_with_the_side_as_suffix()
    {
        foreach (var part in BodyRegions.All.Where(r => r.Side is not null).GroupBy(r => r.Part))
        {
            Assert.Equal([BodySide.Left, BodySide.Right], part.Select(r => r.Side!.Value));
            Assert.All(part, r => Assert.Equal(r.Part + r.Side, r.Id));
            Assert.All(part, r => Assert.Equal(BodyViews.Both, r.Views));
        }
    }

    [Fact]
    public void Central_regions_have_no_side_and_belong_to_head_and_torso()
    {
        Assert.All(BodyRegions.All.Where(r => r.Side is null), r =>
        {
            Assert.Equal(r.Id, r.Part);
            Assert.Equal(BodyRegionGroup.HeadAndTorso, r.Group);
        });
    }

    [Theory]
    [InlineData(BodyViews.Front, "head", "chest", "abdomen")]
    [InlineData(BodyViews.Back, "backOfHead", "upperBack", "lowerBack")]
    public void Each_view_shows_24_regions_with_its_own_head_and_torso(BodyViews view, params string[] own)
    {
        var regions = BodyRegions.In(view).Select(r => r.Id).ToList();

        Assert.Equal(24, regions.Count);
        Assert.Equal([.. own.Prepend("neck").Order()], regions.Where(id => BodyRegions.Get(id).Side is null).Order());
    }

    [Theory]
    [InlineData("kneeLeft", "BodyRegion_KneeLeft")]
    [InlineData("backOfHead", "BodyRegion_BackOfHead")]
    public void Label_key_follows_the_id(string id, string expected)
    {
        Assert.Equal(expected, BodyRegions.Get(id).LabelKey);
    }

    [Fact]
    public void Unknown_ids_are_rejected()
    {
        Assert.False(BodyRegions.IsKnown("KneeLeft"));
        Assert.Throws<ArgumentOutOfRangeException>(() => BodyRegions.Get("toe"));
    }
}
