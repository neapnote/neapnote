using Bunit;
using Microsoft.AspNetCore.Components;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Ui.Components;

namespace Neapnote.Ui.Tests.Components;

public class TagPickerTests : UiTestContext
{
    private static readonly TagOption[] Favorites = [new("a", "Alpha"), new("b", "Beta")];
    private static readonly TagOption[] Others = [new("c", "Gamma"), new("d", "Delta")];

    private IRenderedComponent<TagPicker> Render(
        Action<string>? toggled = null,
        Func<string, string?, Task<AddCustomTagResult>>? create = null,
        IReadOnlyList<TagOption>? favorites = null,
        IReadOnlyCollection<string>? selected = null) =>
        Render<TagPicker>(p => p
            .Add(c => c.Label, "Symptoms")
            .Add(c => c.Favorites, favorites ?? Favorites)
            .Add(c => c.Others, Others)
            .Add(c => c.Selected, selected ?? [])
            .Add(c => c.OnToggle, EventCallback.Factory.Create<string>(this, id => toggled?.Invoke(id)))
            .Add(c => c.CreateTag, create));

    [Fact]
    public void Favorites_come_first_under_their_own_heading()
    {
        var cut = Render();

        Assert.Equal(["Alpha", "Beta", "Gamma", "Delta"], cut.FindAll(".tag-chip").Select(c => c.TextContent));
        Assert.Equal(["Often used", "More"], cut.FindAll(".tag-picker__heading").Select(h => h.TextContent));
    }

    [Fact]
    public void Without_favorites_there_are_no_headings()
    {
        var cut = Render(favorites: []);

        Assert.Empty(cut.FindAll(".tag-picker__heading"));
        Assert.Equal(2, cut.FindAll(".tag-chip").Count);
    }

    [Fact]
    public void Selected_tags_are_pressed_and_tapping_reports_the_id()
    {
        string? toggled = null;
        var cut = Render(id => toggled = id, selected: ["b"]);

        Assert.Equal("true", cut.FindAll(".tag-chip")[1].GetAttribute("aria-pressed"));
        Assert.Equal("false", cut.FindAll(".tag-chip")[0].GetAttribute("aria-pressed"));

        cut.FindAll(".tag-chip")[3].Click();

        Assert.Equal("d", toggled);
    }

    [Fact]
    public void Without_a_create_callback_the_own_tag_button_is_missing()
    {
        Assert.DoesNotContain("Own entry", Render().Markup);
    }

    [Fact]
    public void A_new_tag_is_created_and_selected()
    {
        string? label = null;
        string? toggled = null;
        var created = CustomTag.Create(ModuleId.Symptoms, "items", "Tinnitus");
        var cut = Render(id => toggled = id, create: (l, _) =>
        {
            label = l;
            return Task.FromResult(new AddCustomTagResult(CustomTagCheck.Valid, created));
        });

        cut.Find("button.button--text").Click();
        cut.Find("input[type=text]").Input("Tinnitus");
        cut.Find("form").Submit();

        Assert.Equal("Tinnitus", label);
        Assert.Equal(created.Id, toggled);
        Assert.Empty(cut.FindAll("form"));
    }

    [Theory]
    [InlineData(CustomTagCheck.Duplicate, "This entry already exists.")]
    [InlineData(CustomTagCheck.Empty, "Please enter a name.")]
    [InlineData(CustomTagCheck.TooLong, "Please use at most 40 characters.")]
    [InlineData(CustomTagCheck.DescriptionTooLong, "The description may have at most 200 characters.")]
    public void Rejected_labels_show_a_message_and_select_nothing(CustomTagCheck check, string message)
    {
        string? toggled = null;
        var cut = Render(id => toggled = id, create: (_, _) => Task.FromResult(new AddCustomTagResult(check, null)));

        cut.Find("button.button--text").Click();
        cut.Find("input[type=text]").Input("x");
        cut.Find("form").Submit();

        Assert.Equal(message, cut.Find("[role=alert]").TextContent);
        Assert.Null(toggled);
        Assert.Single(cut.FindAll("form"));
    }

    [Fact]
    public void The_description_is_passed_on_with_the_label()
    {
        string? description = "unset";
        var created = CustomTag.Create(ModuleId.Symptoms, "items", "Tinnitus", "A ringing in the ears.");
        var cut = Render(create: (_, d) =>
        {
            description = d;
            return Task.FromResult(new AddCustomTagResult(CustomTagCheck.Valid, created));
        });
        cut.Find("button.button--text").Click();

        cut.Find("textarea").Input("A ringing in the ears.");
        cut.Find("input[type=text]").Input("Tinnitus");
        cut.Find("form").Submit();

        Assert.Equal("A ringing in the ears.", description);
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public void Without_a_description_none_is_passed_as_blank_text()
    {
        string? description = "unset";
        var created = CustomTag.Create(ModuleId.Symptoms, "items", "Tinnitus");
        var cut = Render(create: (_, d) =>
        {
            description = d;
            return Task.FromResult(new AddCustomTagResult(CustomTagCheck.Valid, created));
        });
        cut.Find("button.button--text").Click();
        cut.Find("input[type=text]").Input("Tinnitus");
        cut.Find("form").Submit();

        Assert.True(string.IsNullOrEmpty(description));
    }

    private IRenderedComponent<TagPicker> RenderCollapsible(
        IReadOnlyCollection<string>? selected = null,
        IReadOnlyList<TagOption>? favorites = null,
        IReadOnlyList<TagOption>? hidden = null,
        Action<string>? restored = null,
        Func<string, string?, Task<AddCustomTagResult>>? create = null) =>
        Render<TagPicker>(p => p
            .Add(c => c.Label, "Symptoms")
            .Add(c => c.CollapseKey, "symptoms.items")
            .Add(c => c.FoldAbove, 3)
            .Add(c => c.Favorites, favorites ?? Favorites)
            .Add(c => c.Others, Others)
            .Add(c => c.HiddenOptions, hidden ?? [])
            .Add(c => c.Selected, selected ?? [])
            .Add(c => c.OnRestore, EventCallback.Factory.Create<string>(this, id => restored?.Invoke(id)))
            .Add(c => c.CreateTag, create));

    private static string[] Chips(IRenderedComponent<TagPicker> cut) =>
        cut.FindAll(".tag-chip").Select(c => c.TextContent).ToArray();

    [Fact]
    public void With_favorites_the_rest_is_folded_behind_a_count_and_can_be_opened_and_closed()
    {
        var cut = RenderCollapsible();

        Assert.Equal(["Alpha", "Beta"], Chips(cut));
        var more = cut.Find(".tag-picker__more");
        Assert.Equal("More (2)", more.TextContent.Trim());
        Assert.Equal("false", more.GetAttribute("aria-expanded"));

        more.Click();

        Assert.Equal(["Alpha", "Beta", "Gamma", "Delta"], Chips(cut));
        Assert.Equal("Show less", cut.Find(".tag-picker__more").TextContent.Trim());
        Assert.Equal("true", cut.Find(".tag-picker__more").GetAttribute("aria-expanded"));

        cut.Find(".tag-picker__more").Click();

        Assert.Equal(["Alpha", "Beta"], Chips(cut));
    }

    [Fact]
    public void The_open_state_lasts_for_the_session_and_is_kept_by_a_new_picker()
    {
        RenderCollapsible().Find(".tag-picker__more").Click();

        var second = RenderCollapsible();

        Assert.Equal(["Alpha", "Beta", "Gamma", "Delta"], Chips(second));
    }

    [Fact]
    public void Without_favorites_everything_is_open_and_there_is_no_fold_button()
    {
        var cut = RenderCollapsible(favorites: []);

        Assert.Equal(["Gamma", "Delta"], Chips(cut));
        Assert.Empty(cut.FindAll(".tag-picker__more"));
        Assert.Empty(cut.FindAll(".tag-picker__heading"));
    }

    [Fact]
    public void A_selected_tag_stays_in_view_when_folded_and_is_not_counted_as_hidden_away()
    {
        var cut = RenderCollapsible(selected: ["d"]);

        Assert.Equal(["Alpha", "Beta", "Delta"], Chips(cut));
        Assert.Equal("More (1)", cut.Find(".tag-picker__more").TextContent.Trim());
    }

    [Fact]
    public void A_tag_that_was_selected_keeps_its_place_after_it_is_taken_out_again()
    {
        var cut = RenderCollapsible(selected: ["d"]);

        cut.Render(p => p.Add(c => c.Selected, []));

        Assert.Equal(["Alpha", "Beta", "Delta"], Chips(cut));
        Assert.Equal("false", cut.FindAll(".tag-chip")[2].GetAttribute("aria-pressed"));
    }

    [Fact]
    public void When_everything_is_in_view_the_fold_button_goes_away()
    {
        var cut = RenderCollapsible(selected: ["c", "d"]);

        Assert.Equal(["Alpha", "Beta", "Gamma", "Delta"], Chips(cut));
        Assert.Empty(cut.FindAll(".tag-picker__more"));
    }

    [Fact]
    public void A_picker_without_a_collapse_key_never_folds()
    {
        var cut = Render();

        Assert.Equal(4, cut.FindAll(".tag-chip").Count);
        Assert.Empty(cut.FindAll(".tag-picker__more"));
    }

    [Fact]
    public void Hidden_tags_appear_only_while_selected_and_stay_after_being_taken_out()
    {
        TagOption[] hidden = [new("h", "Hidden one", Hidden: true), new("i", "Hidden two", Hidden: true)];
        var cut = RenderCollapsible(hidden: hidden);
        Assert.DoesNotContain("Hidden one", Chips(cut));

        cut.Render(p => p.Add(c => c.Selected, ["h"]));
        Assert.Equal(["Alpha", "Beta", "Hidden one"], Chips(cut));
        Assert.Equal("true", cut.FindAll(".tag-chip")[2].GetAttribute("aria-pressed"));

        cut.Render(p => p.Add(c => c.Selected, []));
        Assert.Equal(["Alpha", "Beta", "Hidden one"], Chips(cut));
        Assert.Equal("false", cut.FindAll(".tag-chip")[2].GetAttribute("aria-pressed"));
    }

    [Fact]
    public void A_selected_hidden_tag_is_shown_even_without_favorites_and_can_be_taken_out_with_one_tap()
    {
        string? toggled = null;
        var cut = Render<TagPicker>(p => p
            .Add(c => c.Label, "Symptoms")
            .Add(c => c.CollapseKey, "symptoms.items")
            .Add(c => c.FoldAbove, 3)
            .Add(c => c.Others, Others)
            .Add(c => c.HiddenOptions, [new TagOption("h", "Hidden one", Hidden: true)])
            .Add(c => c.Selected, ["h"])
            .Add(c => c.OnToggle, EventCallback.Factory.Create<string>(this, id => toggled = id)));

        Assert.Equal(["Gamma", "Delta", "Hidden one"], Chips(cut));

        cut.FindAll(".tag-chip")[2].Click();

        Assert.Equal("h", toggled);
    }

    [Fact]
    public void A_name_that_belongs_to_a_hidden_tag_offers_to_show_it_instead_of_creating_one()
    {
        string? restored = null;
        var cut = RenderCollapsible(restored: id => restored = id, create: (_, _) =>
            Task.FromResult(new AddCustomTagResult(CustomTagCheck.HiddenDuplicate, null, "h")));
        cut.Find(".tag-picker__more + button").Click();
        cut.Find("input[type=text]").Input("  Hidden   one ");
        cut.Find("form").Submit();

        Assert.Equal("“Hidden one” is hidden.", cut.Find("[role=alert]").TextContent);
        Assert.Null(restored);

        cut.FindAll("button").Single(b => b.TextContent == "Show and select").Click();

        Assert.Equal("h", restored);
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public void Typing_again_takes_the_offer_back()
    {
        var cut = RenderCollapsible(create: (_, _) =>
            Task.FromResult(new AddCustomTagResult(CustomTagCheck.HiddenDuplicate, null, "h")));
        cut.Find(".tag-picker__more + button").Click();
        cut.Find("input[type=text]").Input("Hidden one");
        cut.Find("form").Submit();

        cut.Find("input[type=text]").Input("Hidden on");

        Assert.Empty(cut.FindAll("[role=alert]"));
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent == "Show and select");
    }

    [Fact]
    public void The_new_tag_dialog_shows_both_fields_with_counters()
    {
        var cut = Render(create: (_, _) => Task.FromResult(new AddCustomTagResult(CustomTagCheck.Empty, null)));
        Assert.Empty(cut.FindAll("dialog"));

        cut.Find(".tag-picker__add").Click();

        Assert.Equal("New entry", cut.Find("dialog h2").TextContent);
        Assert.Equal("Symptoms", cut.Find(".tag-dialog__context").TextContent);
        Assert.Equal(["Name", "Description (optional)"], cut.FindAll("dialog label").Select(l => l.TextContent));
        Assert.Equal(["0 / 40", "0 / 200"], cut.FindAll(".tag-dialog__count").Select(c => c.TextContent));

        cut.Find("input[type=text]").Input("Tinnitus");
        cut.Find("textarea").Input("Ringing");

        Assert.Equal(["8 / 40", "7 / 200"], cut.FindAll(".tag-dialog__count").Select(c => c.TextContent));
    }

    [Fact]
    public void Cancelling_or_closing_the_dialog_creates_nothing_and_removes_it()
    {
        var created = 0;
        var cut = Render(create: (_, _) =>
        {
            created++;
            return Task.FromResult(new AddCustomTagResult(CustomTagCheck.Empty, null));
        });
        cut.Find(".tag-picker__add").Click();

        cut.FindAll("dialog button").Single(b => b.TextContent == "Cancel").Click();

        Assert.Empty(cut.FindAll("dialog"));
        cut.Find(".tag-picker__add").Click();
        cut.Find("dialog").TriggerEvent("onclose", EventArgs.Empty);
        Assert.Empty(cut.FindAll("dialog"));
        Assert.Equal(0, created);
    }

    [Fact]
    public void A_rejected_name_is_reported_under_the_name_and_a_long_description_under_the_description()
    {
        var check = CustomTagCheck.Duplicate;
        var cut = Render(create: (_, _) => Task.FromResult(new AddCustomTagResult(check, null)));
        cut.Find(".tag-picker__add").Click();

        cut.Find("form").Submit();
        var fields = cut.FindAll(".tag-dialog__field");
        Assert.Equal("This entry already exists.", fields[0].QuerySelector("[role=alert]")!.TextContent);
        Assert.Null(fields[1].QuerySelector("[role=alert]"));

        check = CustomTagCheck.DescriptionTooLong;
        cut.Find("form").Submit();
        fields = cut.FindAll(".tag-dialog__field");
        Assert.Null(fields[0].QuerySelector("[role=alert]"));
        Assert.Equal("The description may have at most 200 characters.", fields[1].QuerySelector("[role=alert]")!.TextContent);
        Assert.Single(cut.FindAll("dialog"));
    }
}
