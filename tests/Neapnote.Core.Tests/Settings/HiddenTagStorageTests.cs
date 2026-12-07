using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.Settings;

public class HiddenTagStorageTests
{
    private const string CustomId = "c:0123456789abcdef0123456789abcdef";

    private readonly FakeSettingsRepository _repository = new();

    private async Task<AppSettings> LoadAsync()
    {
        var service = new AppSettingsService(_repository, new FakeClock(new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero)));
        await service.EnsureLoadedAsync();
        return service.Current;
    }

    [Fact]
    public async Task Settings_stored_before_hiding_existed_load_as_nothing_hidden()
    {
        _repository.Values["app.modules"] = """[{"module":"symptoms","enabled":true,"order":0,"detailLevel":0}]""";
        _repository.Values["app.customTags"] =
            $$"""[{"id":"{{CustomId}}","module":"symptoms","fieldKey":"items","label":"Ohrensausen"}]""";

        var settings = await LoadAsync();

        Assert.True(settings.Modules.Single(m => m.Module == ModuleId.Symptoms).HiddenTags.IsEmpty);
        Assert.False(Assert.Single(settings.CustomTags).Hidden);
        Assert.False(settings.IsTagHidden(ModuleId.Symptoms, "items", CustomId));
    }

    [Fact]
    public async Task Hidden_custom_and_catalog_tags_are_read()
    {
        _repository.Values["app.modules"] =
            """[{"module":"symptoms","enabled":true,"order":0,"detailLevel":0,"hiddenTags":{"items":["brainFog","nausea"]}}]""";
        _repository.Values["app.customTags"] =
            $$"""[{"id":"{{CustomId}}","module":"symptoms","fieldKey":"items","label":"Ohrensausen","hidden":true}]""";

        var settings = await LoadAsync();

        Assert.True(settings.IsTagHidden(ModuleId.Symptoms, "items", "brainFog"));
        Assert.True(settings.IsTagHidden(ModuleId.Symptoms, "items", "nausea"));
        Assert.False(settings.IsTagHidden(ModuleId.Symptoms, "items", "fatigue"));
        Assert.True(settings.IsTagHidden(ModuleId.Symptoms, "items", CustomId));
        Assert.False(settings.IsTagHidden(ModuleId.Nutrition, "tags", CustomId));
    }

    [Fact]
    public async Task Unknown_fields_and_ids_in_the_hidden_list_are_dropped()
    {
        _repository.Values["app.modules"] =
            """[{"module":"symptoms","enabled":true,"order":0,"detailLevel":0,"hiddenTags":{"items":["brainFog","brainFog","nope"],"other":["fatigue"]}}]""";

        var hidden = (await LoadAsync()).Modules.Single(m => m.Module == ModuleId.Symptoms).HiddenTags;

        Assert.Equal([("items", "brainFog")], hidden.Items);
    }

    [Fact]
    public async Task A_tag_is_not_hidden_in_a_module_it_does_not_belong_to()
    {
        _repository.Values["app.modules"] =
            """[{"module":"nutrition","enabled":true,"order":0,"detailLevel":0,"hiddenTags":{"tags":["brainFog"]}}]""";

        var settings = await LoadAsync();

        Assert.True(settings.Modules.Single(m => m.Module == ModuleId.Nutrition).HiddenTags.IsEmpty);
    }

    [Fact]
    public void Hidden_sets_compare_by_content_and_ignore_the_order_of_insertion()
    {
        var a = HiddenCatalogTags.None.With("items", "nausea", true).With("items", "brainFog", true);
        var b = HiddenCatalogTags.From([("items", "brainFog"), ("items", "nausea")]);

        Assert.Equal(a, b);
        Assert.Equal(HiddenCatalogTags.None, a.With("items", "nausea", false).With("items", "brainFog", false));
        Assert.NotEqual(a, HiddenCatalogTags.None);
    }

    [Fact]
    public async Task Hidden_tags_survive_saving_the_modules_again()
    {
        _repository.Values["app.modules"] =
            """[{"module":"symptoms","enabled":true,"order":0,"detailLevel":0,"hiddenTags":{"items":["brainFog"]}}]""";
        var service = new AppSettingsService(_repository, new FakeClock(new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero)));
        await service.EnsureLoadedAsync();

        await service.SaveModulesAsync(ModuleSettings.Move(service.Current.Modules, ModuleId.Symptoms, 2));

        var reloaded = await LoadAsync();
        Assert.True(reloaded.IsTagHidden(ModuleId.Symptoms, "items", "brainFog"));
    }
}
