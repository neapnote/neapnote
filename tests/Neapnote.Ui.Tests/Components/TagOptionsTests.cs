using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Neapnote.Core.Modules;
using Neapnote.Ui.Components;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Tests.Components;

public class TagOptionsTests : UiTestContext
{
    private IStringLocalizer<Strings> Localizer => Services.GetRequiredService<IStringLocalizer<Strings>>();

    [Fact]
    public async Task Hidden_tags_stay_in_the_list_with_their_name_and_a_flag()
    {
        await Settings.EnsureLoadedAsync();
        var custom = (await Settings.AddCustomTagAsync(ModuleId.Symptoms, "items", "Ohrensausen", [])).Tag!;
        await Settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", custom.Id, true);
        await Settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);

        var options = TagOptions.Build(Settings.Current, Localizer, ModuleId.Symptoms, "items", ModuleCatalog.SymptomTags);

        Assert.Equal(ModuleCatalog.SymptomTags.Count + 1, options.Count);
        Assert.Equal(new TagOption("brainFog", "Brain fog", "SymptomsTagHelp_BrainFog", Hidden: true), options["brainFog"]);
        Assert.False(options["fatigue"].Hidden);
        Assert.Equal("Ohrensausen", options[custom.Id].Label);
        Assert.True(options[custom.Id].Hidden);
        Assert.Equal(custom.Id, options.Keys.Last());
    }

    [Fact]
    public void Catalog_labels_are_localized_and_carry_the_tag_id()
    {
        var labels = TagOptions.CatalogLabels(Localizer, ModuleCatalog.SymptomTags);

        Assert.Contains(labels, l => l.Id == "brainFog" && l.Label == "Brain fog");
        Assert.Equal(ModuleCatalog.SymptomTags.Count, labels.Count);
    }
}
