using Bunit;
using Microsoft.AspNetCore.Components;
using Neapnote.Core.Modules;
using Neapnote.Ui.Components;

namespace Neapnote.Ui.Tests.Components;

public class BodyMapTests : UiTestContext
{
    public static TheoryData<BodyViews> SingleViews => new(BodyViews.Front, BodyViews.Back);

    [Theory]
    [MemberData(nameof(SingleViews))]
    public void Every_region_of_a_view_is_drawn_once(BodyViews view)
    {
        var placed = BodyMapGeometry.For(view).Select(p => p.Region.Id);

        Assert.Equal(BodyRegions.In(view).Select(r => r.Id), placed);
    }

    // 48 px at the narrowest drawing width (energy-saving UX).
    [Theory]
    [MemberData(nameof(SingleViews))]
    public void Every_hit_area_is_at_least_48_px_at_the_narrowest_width(BodyViews view)
    {
        var minUnits = 48 * BodyMapGeometry.Width / BodyMapGeometry.MinRenderWidth;

        Assert.All(BodyMapGeometry.For(view), p =>
        {
            Assert.True(p.Hit.Width >= minUnits && p.Hit.Height >= minUnits, $"{p.Region.Id}: {p.Hit}");
        });
    }

    [Theory]
    [MemberData(nameof(SingleViews))]
    public void Hit_areas_lie_inside_the_drawing_and_do_not_overlap(BodyViews view)
    {
        var placed = BodyMapGeometry.For(view);

        Assert.All(placed, p =>
        {
            Assert.True(p.Hit.X >= 0 && p.Hit.Y >= 0, p.Region.Id);
            Assert.True(p.Hit.Right <= BodyMapGeometry.Width && p.Hit.Bottom <= BodyMapGeometry.Height, p.Region.Id);
        });

        var overlapping = placed.SelectMany((a, i) => placed.Skip(i + 1).Where(b => a.Hit.Overlaps(b.Hit))
            .Select(b => $"{a.Region.Id}/{b.Region.Id}")).ToList();
        Assert.Empty(overlapping);
    }

    [Theory]
    [MemberData(nameof(SingleViews))]
    public void The_badge_of_a_region_sits_inside_its_own_zone_and_hit_area(BodyViews view)
    {
        Assert.All(BodyMapGeometry.For(view), p =>
        {
            Assert.True(p.Hit.Contains(p.Anchor), $"{p.Region.Id}: hit");
            Assert.True(Inside(p.Zone, p.Anchor), $"{p.Region.Id}: zone");
        });
    }

    // Even-odd ray casting.
    private static bool Inside(IReadOnlyList<MapPoint> polygon, MapPoint p)
    {
        var inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var (a, b) = (polygon[i], polygon[j]);
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < ((b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y)) + a.X)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    // The front view faces the viewer: the person's left knee is on the right of the image.
    [Theory]
    [InlineData(BodyViews.Front, "kneeLeft", true)]
    [InlineData(BodyViews.Front, "kneeRight", false)]
    [InlineData(BodyViews.Back, "kneeLeft", false)]
    [InlineData(BodyViews.Back, "handRight", true)]
    public void Sides_are_seen_from_the_person(BodyViews view, string regionId, bool onImageRight)
    {
        var placed = BodyMapGeometry.For(view).Single(p => p.Region.Id == regionId);

        Assert.Equal(onImageRight, placed.Anchor.X > BodyMapGeometry.Width / 2);
        Assert.Equal(onImageRight, placed.Hit.X >= BodyMapGeometry.Width / 2);
    }

    [Fact]
    public void Tapping_a_hit_area_reports_its_region()
    {
        string? tapped = null;
        var cut = Render<BodyMap>(p => p
            .Add(c => c.View, BodyViews.Front)
            .Add(c => c.OnRegionTap, EventCallback.Factory.Create<string>(this, id => tapped = id)));

        cut.Find("rect.body-map__hit[data-region=kneeLeft]").Click();

        Assert.Equal("kneeLeft", tapped);
    }

    [Fact]
    public void Enter_on_a_focused_region_reports_it()
    {
        string? tapped = null;
        var cut = Render<BodyMap>(p => p
            .Add(c => c.View, BodyViews.Back)
            .Add(c => c.OnRegionTap, EventCallback.Factory.Create<string>(this, id => tapped = id)));

        cut.Find("rect.body-map__hit[data-region=lowerBack]").KeyDown("Enter");

        Assert.Equal("lowerBack", tapped);
    }

    [Fact]
    public void Hit_areas_are_labeled_buttons_that_read_out_the_value()
    {
        var cut = Render<BodyMap>(p => p
            .Add(c => c.Marks, new Dictionary<string, BodyMapMark> { ["kneeLeft"] = new(6, "Moderate"), ["head"] = new(null) }));

        var buttons = cut.FindAll("[role=button]");
        Assert.Equal(24, buttons.Count);

        var knee = cut.Find("[role=button][data-region=kneeLeft]");
        Assert.Equal("Left knee, Moderate", knee.GetAttribute("aria-label"));
        Assert.Equal("true", knee.GetAttribute("aria-pressed"));
        Assert.Equal("Head", cut.Find("[role=button][data-region=head]").GetAttribute("aria-label"));
        Assert.Equal("false", cut.Find("[role=button][data-region=kneeRight]").GetAttribute("aria-pressed"));
    }

    [Fact]
    public void Marks_tint_their_region_by_level_and_selected_regions_are_outlined_as_one()
    {
        var cut = Render<BodyMap>(p => p
            .Add(c => c.SelectedRegionIds, ["head", "neck"])
            .Add(c => c.Marks, new Dictionary<string, BodyMapMark>
            {
                ["head"] = new(9),
                ["neck"] = new(9),
                ["chest"] = new(null),
            }));

        var head = cut.Find(".body-map__region[data-region=head]");
        Assert.Contains("body-map__region--marked", head.ClassName);
        Assert.Equal("--level: 9", head.GetAttribute("style"));
        Assert.Contains("body-map__region--unrated", cut.Find(".body-map__region[data-region=chest]").ClassName);
        Assert.Null(cut.Find(".body-map__region[data-region=abdomen]").GetAttribute("style"));
        Assert.Empty(cut.FindAll(".body-map__badge, text.body-map__badge-text"));

        Assert.Equal("true", cut.Find("[role=button][data-region=neck]").GetAttribute("aria-current"));
        Assert.Single(cut.FindAll(".body-map__selection-contour"));
        Assert.Equal(2, cut.FindAll("clipPath[id$=-selection] polygon").Count);
    }

    [Fact]
    public void Borders_show_only_where_the_value_changes()
    {
        var edges = BodyMapGeometry.Edges(BodyViews.Front);
        var neckChest = edges.Count(e => Between(e, "neck", "chest"));
        var marks = new Dictionary<string, BodyMapMark> { ["neck"] = new(5), ["chest"] = new(5), ["abdomen"] = new(8) };

        var cut = Render<BodyMap>(p => p.Add(c => c.Marks, marks));
        var lines = cut.FindAll(".body-map__borders line");

        // neck/chest share a value: no border; other borders of marked regions are fine lines; elsewhere faint guides.
        Assert.True(neckChest > 0);
        Assert.Equal(edges.Count - neckChest, lines.Count);
        Assert.Equal(edges.Count(e => marks.ContainsKey(e.RegionA) || marks.ContainsKey(e.RegionB)) - neckChest,
            lines.Count(l => l.ClassName == "body-map__border"));
        Assert.Contains(lines, l => l.ClassList.Contains("body-map__border--guide"));
    }

    [Fact]
    public void Neighboring_zones_share_their_borders()
    {
        var edges = BodyMapGeometry.Edges(BodyViews.Front);

        string[][] neighbors =
        [
            ["head", "neck"], ["neck", "chest"], ["neck", "shoulderRight"], ["chest", "shoulderLeft"], ["chest", "abdomen"],
            ["abdomen", "hipLeft"], ["shoulderRight", "upperArmRight"], ["upperArmRight", "elbowRight"],
            ["elbowRight", "forearmRight"], ["forearmRight", "handRight"], ["hipLeft", "thighLeft"],
            ["thighLeft", "kneeLeft"], ["kneeLeft", "lowerLegLeft"], ["lowerLegLeft", "footLeft"],
        ];
        Assert.All(neighbors, n => Assert.True(edges.Any(e => Between(e, n[0], n[1])), $"{n[0]}/{n[1]}"));
    }

    [Theory]
    [MemberData(nameof(SingleViews))]
    public void Each_view_has_its_own_anatomical_lines(BodyViews view)
    {
        var lines = BodyMapGeometry.Anatomy(view);
        var other = BodyMapGeometry.Anatomy(view == BodyViews.Front ? BodyViews.Back : BodyViews.Front);

        Assert.NotEmpty(lines);
        Assert.Empty(lines.Intersect(other));
    }

    [Fact]
    public void A_rectangle_from_head_to_chest_catches_head_neck_and_chest_but_not_the_arms()
    {
        var ids = BodyMapGeometry.RegionsIn(BodyViews.Front, new MapRect(95, 10, 50, 120));

        Assert.Equal(["head", "neck", "chest"], ids);
    }

    [Theory]
    [MemberData(nameof(SingleViews))]
    public void Every_region_has_a_visible_area(BodyViews view)
    {
        var samples = BodyMapGeometry.AreaSamples(view);

        Assert.All(BodyMapGeometry.For(view), p => Assert.True(samples[p.Region.Id].Length >= 20, p.Region.Id));
    }

    [Fact]
    public void A_rectangle_catches_a_region_once_it_covers_a_tenth_of_it()
    {
        var thigh = BodyMapGeometry.AreaSamples(BodyViews.Front)["thighRight"];
        var top = thigh.Min(p => p.Y);
        var height = thigh.Max(p => p.Y) - top;
        MapRect Band(double share) => new(70, top - 1, 60, (height * share) + 1);

        Assert.Contains("thighRight", BodyMapGeometry.RegionsIn(BodyViews.Front, Band(0.15)));
        Assert.DoesNotContain("thighRight", BodyMapGeometry.RegionsIn(BodyViews.Front, Band(0.04)));
    }

    [Fact]
    public async Task A_drawn_rectangle_reports_the_regions_of_the_current_view()
    {
        IReadOnlyList<string>? selected = null;
        var cut = Render<BodyMap>(p => p
            .Add(c => c.View, BodyViews.Back)
            .Add(c => c.OnRegionsSelected, EventCallback.Factory.Create<IReadOnlyList<string>>(this, ids => selected = ids)));

        // Drawn from the lower right to the upper left: the corners may come in any order.
        await cut.InvokeAsync(() => cut.Instance.OnAreaSelected(150, 200, 90, 90));

        Assert.Equal(["upperBack", "lowerBack"], selected);
        Assert.Single(cut.FindAll(".body-map__lasso"));
    }

    [Fact]
    public async Task A_rectangle_that_catches_nothing_reports_nothing()
    {
        var raised = false;
        var cut = Render<BodyMap>(p => p
            .Add(c => c.OnRegionsSelected, EventCallback.Factory.Create<IReadOnlyList<string>>(this, _ => raised = true)));

        await cut.InvokeAsync(() => cut.Instance.OnAreaSelected(1, 300, 20, 330));

        Assert.False(raised);
    }

    private static bool Between(ZoneEdge e, string a, string b) =>
        (e.RegionA == a && e.RegionB == b) || (e.RegionA == b && e.RegionB == a);

    [Fact]
    public void The_front_shows_r_on_the_left_and_the_back_l()
    {
        var front = Render<BodyMap>(p => p.Add(c => c.View, BodyViews.Front));
        var back = Render<BodyMap>(p => p.Add(c => c.View, BodyViews.Back));

        Assert.Equal(["R", "L"], front.FindAll(".body-map__side").Select(t => t.TextContent));
        Assert.Equal(["L", "R"], back.FindAll(".body-map__side").Select(t => t.TextContent));
    }

    [Fact]
    public void Every_region_is_the_outline_clipped_to_its_own_zone()
    {
        var cut = Render<BodyMap>(p => p.Add(c => c.View, BodyViews.Both).Add(c => c.ReadOnly, true));

        var clipIds = cut.FindAll("clipPath").Select(c => c.Id).ToList();
        Assert.Equal(clipIds.Count, clipIds.Distinct().Count());

        var regions = cut.FindAll(".body-map__region");
        Assert.Equal(48, regions.Count);
        Assert.All(regions, r =>
        {
            var clip = r.GetAttribute("clip-path")!;
            Assert.EndsWith($"-{r.GetAttribute("data-region")})", clip);
            Assert.Contains(clip[5..^1], clipIds);
        });
    }

    [Fact]
    public void Two_maps_on_one_page_do_not_share_element_ids()
    {
        var a = Render<BodyMap>().FindAll("[id]").Select(e => e.Id);
        var b = Render<BodyMap>().FindAll("[id]").Select(e => e.Id);

        Assert.Empty(a.Intersect(b));
    }

    [Fact]
    public void Read_only_map_has_no_tap_targets_and_can_show_both_views()
    {
        var cut = Render<BodyMap>(p => p
            .Add(c => c.View, BodyViews.Both)
            .Add(c => c.ReadOnly, true)
            .Add(c => c.Label, "Pain on 3 days")
            .Add(c => c.Marks, new Dictionary<string, BodyMapMark> { ["neck"] = new(4) }));

        Assert.Empty(cut.FindAll(".body-map__hit"));
        Assert.Empty(cut.FindAll("[role=button]"));
        Assert.Empty(cut.FindAll(".body-map__lasso"));

        var views = cut.FindAll("svg");
        Assert.Equal(2, views.Count);
        Assert.All(views, v => Assert.Equal("img", v.GetAttribute("role")));
        Assert.All(views, v => Assert.Equal("Pain on 3 days", v.GetAttribute("aria-label")));

        // The neck belongs to both views.
        Assert.Equal(2, cut.FindAll(".body-map__region--marked").Count);
        Assert.Single(cut.FindAll(".body-map__region[data-region=head]"));
        Assert.Single(cut.FindAll(".body-map__region[data-region=backOfHead]"));
    }

    [Fact]
    public async Task German_labels_follow_the_grammatical_gender()
    {
        await Settings.UpdatePreferencesAsync(p => p with { Culture = "de" });

        var cut = Render<BodyMap>(p => p.Add(c => c.View, BodyViews.Back));

        Assert.Equal("Linkes Knie", cut.Find("[data-region=kneeLeft][role=button]").GetAttribute("aria-label"));
        Assert.Equal("Rechte Hand", cut.Find("[data-region=handRight][role=button]").GetAttribute("aria-label"));
        Assert.Equal("Rückseite", cut.Find("svg").GetAttribute("aria-label"));
    }
}
