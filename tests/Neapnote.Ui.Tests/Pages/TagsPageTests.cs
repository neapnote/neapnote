using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Modules;
using Neapnote.Ui.Help;
using Neapnote.Ui.Pages;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Tests.Pages;

public class TagsPageTests : UiTestContext
{
    private async Task<IRenderedComponent<TagsPage>> RenderAsync()
    {
        await Settings.EnsureLoadedAsync();
        return Render<TagsPage>();
    }

    private static AngleSharp.Dom.IElement Section(IRenderedComponent<TagsPage> cut, string module) =>
        cut.FindAll("section").Single(s => s.QuerySelector("h2")!.TextContent == module);

    private static IEnumerable<string> Names(AngleSharp.Dom.IElement list) =>
        list.QuerySelectorAll(".list-row__name").Select(n => n.TextContent);

    [Fact]
    public async Task Shows_a_group_per_tag_field_with_all_tags_shown()
    {
        var cut = await RenderAsync();

        Assert.Equal(
            ["Pain", "Symptoms", "Movement", "Food", "Medication & supplements"],
            cut.FindAll("section h2").Select(h => h.TextContent));
        Assert.Equal(["Type of pain"], Section(cut, "Pain").QuerySelectorAll(".group-hint").Select(h => h.TextContent));
        Assert.Equal(ModuleCatalog.SymptomTags.Count, Names(Section(cut, "Symptoms")).Count());
        Assert.Empty(cut.FindAll("h3"));
    }

    [Fact]
    public async Task An_own_tag_shows_its_description_in_the_row_and_a_repeated_field_name_is_left_out()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.AddCustomTagAsync(ModuleId.Symptoms, "items", "Tinnitus", [], "A ringing in the ears.");
        await Settings.AddCustomTagAsync(ModuleId.Symptoms, "items", "Kribbeln", []);

        var cut = Render<TagsPage>();

        var rows = Section(cut, "Symptoms").QuerySelectorAll(".tag-row");
        Assert.Equal("A ringing in the ears.", rows.Single(r => r.TextContent.Contains("Tinnitus")).QuerySelector(".tag-row__description")!.TextContent);
        Assert.Null(rows.Single(r => r.TextContent.Contains("Kribbeln")).QuerySelector(".tag-row__description"));
        Assert.Empty(Section(cut, "Symptoms").QuerySelectorAll(".group-hint"));
        Assert.Single(Section(cut, "Pain").QuerySelectorAll(".group-hint"));
    }

    [Fact]
    public async Task Hiding_a_catalog_tag_moves_it_to_the_hidden_list_and_it_can_be_shown_again()
    {
        var cut = await RenderAsync();

        cut.Find("button[aria-label='Hide Brain fog']").Click();

        var section = Section(cut, "Symptoms");
        Assert.Equal("Hidden (1)", section.QuerySelector("h3")!.TextContent);
        Assert.Equal(["Brain fog"], Names(section.QuerySelectorAll("ul")[1]));
        Assert.DoesNotContain("Brain fog", Names(section.QuerySelectorAll("ul")[0]));
        Assert.True(Settings.Current.IsTagHidden(ModuleId.Symptoms, "items", "brainFog"));

        cut.Find("button[aria-label='Show Brain fog']").Click();

        Assert.Empty(cut.FindAll("h3"));
        Assert.Contains("Brain fog", Names(Section(cut, "Symptoms")));
        Assert.False(Settings.Current.IsTagHidden(ModuleId.Symptoms, "items", "brainFog"));
    }

    [Fact]
    public async Task Catalog_tags_cannot_be_edited_but_own_tags_can_be_renamed_with_a_new_description()
    {
        await Settings.EnsureLoadedAsync();
        var tag = (await Settings.AddCustomTagAsync(ModuleId.Symptoms, "items", "Ohrensausen", [], "alt")).Tag!;
        var cut = Render<TagsPage>();
        Assert.Empty(cut.FindAll("button[aria-label='Edit Brain fog']"));

        cut.Find("button[aria-label='Edit Ohrensausen']").Click();
        Assert.Equal("Ohrensausen", cut.Find("input.text-input").GetAttribute("value"));
        Assert.Equal("alt", cut.Find("textarea").GetAttribute("value"));
        cut.Find("input.text-input").Input("Tinnitus");
        cut.Find("textarea").Input("neu");
        cut.Find("form").Submit();

        var stored = Settings.Current.CustomTags.Single();
        Assert.Equal((tag.Id, "Tinnitus", "neu"), (stored.Id, stored.Label, stored.Description));
        Assert.Empty(cut.FindAll("form"));
        Assert.Contains("Tinnitus", Names(Section(cut, "Symptoms")));
    }

    [Fact]
    public async Task Renaming_into_a_hidden_or_catalog_name_shows_an_error_and_keeps_editing()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.AddCustomTagAsync(ModuleId.Symptoms, "items", "Ohrensausen", []);
        var other = (await Settings.AddCustomTagAsync(ModuleId.Symptoms, "items", "Kribbeln", [])).Tag!;
        await Settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", other.Id, true);
        await Settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);
        var cut = Render<TagsPage>();
        cut.Find("button[aria-label='Edit Ohrensausen']").Click();

        foreach (var name in new[] { "kribbeln", "Brain fog" })
        {
            cut.Find("input.text-input").Input(name);
            cut.Find("form").Submit();

            Assert.Equal("This entry already exists.", cut.Find(".field-error").TextContent.Trim());
        }

        Assert.Single(cut.FindAll("form"));
        Assert.Equal("Ohrensausen", Settings.Current.CustomTags.First().Label);

        cut.Find("form button[type=button]").Click();
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public async Task Hidden_tags_keep_their_explanations_on_the_explanations_page_and_for_long_press()
    {
        await Settings.EnsureLoadedAsync();
        var tag = (await Settings.AddCustomTagAsync(ModuleId.Symptoms, "items", "Tinnitus", [], "A ringing in the ears.")).Tag!;
        await Settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", tag.Id, true);
        await Settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);

        var explanations = Render<ExplanationsPage>();
        var resolver = Services.GetRequiredService<HelpResolver>();

        Assert.Contains("Brain fog", explanations.Markup);
        Assert.Contains("Trouble thinking clearly", explanations.Markup);
        Assert.Contains("A ringing in the ears.", explanations.Markup);
        Assert.StartsWith("Trouble thinking clearly", resolver.Resolve("SymptomsTagHelp_BrainFog")!.Body);
        Assert.Equal("A ringing in the ears.", resolver.Resolve(tag.Id)!.Body);
    }

    [Fact]
    public async Task The_settings_hub_links_to_the_page()
    {
        await Settings.EnsureLoadedAsync();

        var cut = Render<SettingsPage>();

        Assert.Contains(cut.FindAll("a.list-row"), a => a.GetAttribute("href") == "settings/tags");
    }

    [Fact]
    public void Every_tag_field_of_a_check_in_module_has_a_label_for_its_group()
    {
        var localizer = Services.GetRequiredService<IStringLocalizer<Strings>>();
        var keys = ModuleCatalog.All
            .Where(m => CheckInModules.IsSupported(m.Id))
            .SelectMany(m => m.Fields.SelectMany(f => f.SubFields.Prepend(f))
                .Where(f => f.Type == FieldType.TagSet)
                .Select(f => $"{m.Id}_{char.ToUpperInvariant(f.Key[0])}{f.Key[1..]}"));

        Assert.All(keys, key => Assert.False(localizer[key].ResourceNotFound, key));
    }

    [Fact]
    public async Task Built_in_and_own_entries_are_listed_apart_only_where_a_field_has_both()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.AddCustomTagAsync(ModuleId.Symptoms, "items", "Tinnitus", []);
        await Settings.AddCustomTagAsync(ModuleId.Medication, "items", "Magnesium", []);

        var cut = Render<TagsPage>();

        Assert.Equal(["Built-in", "Your own"], Section(cut, "Symptoms").QuerySelectorAll("h3").Select(h => h.TextContent));
        Assert.Equal(ModuleCatalog.SymptomTags.Count, Names(Section(cut, "Symptoms").QuerySelector("ul[aria-label=Built-in]")!).Count());
        Assert.Equal(["Tinnitus"], Names(Section(cut, "Symptoms").QuerySelector("ul[aria-label='Your own']")!));
        Assert.Empty(Section(cut, "Movement").QuerySelectorAll("h3"));
        Assert.Empty(Section(cut, "Medication & supplements").QuerySelectorAll("h3"));
    }
}
