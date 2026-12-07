using Neapnote.Core.CheckIn;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.Settings;

public class TagManagementTests
{
    private static readonly TagLabel[] Catalog = [new("fatigue", "Fatigue"), new("brainFog", "Brain fog")];

    private readonly FakeSettingsRepository _repository = new();

    private AppSettingsService CreateService() =>
        new(_repository, new FakeClock(new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero)));

    private static async Task<CustomTag> AddAsync(AppSettingsService service, string label, string? description = null) =>
        (await service.AddCustomTagAsync(ModuleId.Symptoms, "items", label, Catalog, description)).Tag!;

    [Fact]
    public async Task A_hidden_custom_tag_stays_stored_with_its_name_and_survives_a_reload()
    {
        var service = CreateService();
        var tag = await AddAsync(service, "Ohrensausen");

        await service.SetTagHiddenAsync(ModuleId.Symptoms, "items", tag.Id, true);

        var reloaded = CreateService();
        await reloaded.EnsureLoadedAsync();
        var stored = Assert.Single(reloaded.Current.CustomTagsFor(ModuleId.Symptoms, "items"));
        Assert.Equal("Ohrensausen", stored.Label);
        Assert.True(reloaded.Current.IsTagHidden(ModuleId.Symptoms, "items", tag.Id));

        await reloaded.SetTagHiddenAsync(ModuleId.Symptoms, "items", tag.Id, false);
        Assert.False(reloaded.Current.IsTagHidden(ModuleId.Symptoms, "items", tag.Id));
    }

    [Fact]
    public async Task A_catalog_tag_can_be_hidden_and_shown_again()
    {
        var service = CreateService();

        await service.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);
        var reloaded = CreateService();
        await reloaded.EnsureLoadedAsync();
        Assert.True(reloaded.Current.IsTagHidden(ModuleId.Symptoms, "items", "brainFog"));
        Assert.False(reloaded.Current.IsTagHidden(ModuleId.Symptoms, "items", "fatigue"));

        await reloaded.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", false);
        Assert.False(reloaded.Current.IsTagHidden(ModuleId.Symptoms, "items", "brainFog"));
    }

    [Fact]
    public async Task Hiding_twice_does_not_write_again_or_raise_changed()
    {
        var service = CreateService();
        await service.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);
        var writes = _repository.Writes;
        var raised = 0;
        service.Changed += () => raised++;

        await service.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);

        Assert.Equal(writes, _repository.Writes);
        Assert.Equal(0, raised);
    }

    [Theory]
    [InlineData("coffee", "items")]
    [InlineData("nope", "items")]
    [InlineData("brainFog", "kinds")]
    public async Task Hiding_a_tag_that_does_not_belong_to_the_field_is_rejected(string tagId, string fieldKey)
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.SetTagHiddenAsync(ModuleId.Symptoms, fieldKey, tagId, true));
    }

    [Fact]
    public async Task A_custom_tag_of_another_field_cannot_be_hidden_through_this_one()
    {
        var service = CreateService();
        var tag = (await service.AddCustomTagAsync(ModuleId.Nutrition, "tags", "Kaffee", [])).Tag!;

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.SetTagHiddenAsync(ModuleId.Symptoms, "items", tag.Id, true));
    }

    [Fact]
    public async Task Renaming_keeps_the_id_and_replaces_label_and_description()
    {
        var service = CreateService();
        var tag = await AddAsync(service, "Ohrensausen", "alt");

        var check = await service.UpdateCustomTagAsync(tag.Id, "  Tinnitus ", null, Catalog);

        Assert.Equal(CustomTagCheck.Valid, check);
        var stored = Assert.Single(service.Current.CustomTags);
        Assert.Equal(tag.Id, stored.Id);
        Assert.Equal("Tinnitus", stored.Label);
        Assert.Null(stored.Description);
    }

    [Fact]
    public async Task A_tag_may_change_only_the_case_of_its_own_name()
    {
        var service = CreateService();
        var tag = await AddAsync(service, "ohrensausen");

        var check = await service.UpdateCustomTagAsync(tag.Id, "Ohrensausen", null, Catalog);

        Assert.Equal(CustomTagCheck.Valid, check);
        Assert.Equal("Ohrensausen", service.Current.CustomTags.Single().Label);
    }

    [Fact]
    public async Task Renaming_into_another_tag_hidden_or_visible_or_a_catalog_label_is_rejected_without_writing()
    {
        var service = CreateService();
        var tag = await AddAsync(service, "Ohrensausen");
        await AddAsync(service, "Kribbeln");
        var hidden = await AddAsync(service, "Frösteln");
        await service.SetTagHiddenAsync(ModuleId.Symptoms, "items", hidden.Id, true);
        await service.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);
        var writes = _repository.Writes;

        Assert.Equal(CustomTagCheck.Duplicate, await service.UpdateCustomTagAsync(tag.Id, "kribbeln", null, Catalog));
        Assert.Equal(CustomTagCheck.Duplicate, await service.UpdateCustomTagAsync(tag.Id, "frösteln", null, Catalog));
        Assert.Equal(CustomTagCheck.Duplicate, await service.UpdateCustomTagAsync(tag.Id, "brain fog", null, Catalog));
        Assert.Equal(CustomTagCheck.Duplicate, await service.UpdateCustomTagAsync(tag.Id, "FATIGUE", null, Catalog));
        Assert.Equal(CustomTagCheck.Empty, await service.UpdateCustomTagAsync(tag.Id, "  ", null, Catalog));
        Assert.Equal(CustomTagCheck.TooLong, await service.UpdateCustomTagAsync(tag.Id, new string('x', 41), null, Catalog));

        Assert.Equal(writes, _repository.Writes);
        Assert.Equal("Ohrensausen", service.Current.CustomTags.First(t => t.Id == tag.Id).Label);
    }

    [Fact]
    public async Task Renaming_an_unknown_tag_is_an_error()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.UpdateCustomTagAsync("c:00000000000000000000000000000000", "x", null, Catalog));
    }

    [Fact]
    public async Task A_new_tag_named_like_a_hidden_custom_tag_offers_to_show_it_instead()
    {
        var service = CreateService();
        var tag = await AddAsync(service, "Ohrensausen");
        await service.SetTagHiddenAsync(ModuleId.Symptoms, "items", tag.Id, true);
        var writes = _repository.Writes;

        var result = await service.AddCustomTagAsync(ModuleId.Symptoms, "items", "ohrensausen", Catalog);

        Assert.Equal(CustomTagCheck.HiddenDuplicate, result.Check);
        Assert.Equal(tag.Id, result.ExistingId);
        Assert.Null(result.Tag);
        Assert.Equal(writes, _repository.Writes);
    }

    [Fact]
    public async Task A_new_tag_named_like_a_hidden_catalog_tag_offers_to_show_it_instead()
    {
        var service = CreateService();
        await service.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);

        var hidden = await service.AddCustomTagAsync(ModuleId.Symptoms, "items", "Brain fog", Catalog);
        var visible = await service.AddCustomTagAsync(ModuleId.Symptoms, "items", "Fatigue", Catalog);

        Assert.Equal(CustomTagCheck.HiddenDuplicate, hidden.Check);
        Assert.Equal("brainFog", hidden.ExistingId);
        Assert.Equal(CustomTagCheck.Duplicate, visible.Check);
    }

    [Fact]
    public void A_visible_match_wins_over_a_hidden_one()
    {
        var verdict = CustomTagRules.Evaluate("a", [new TagLabel("x", "A", Hidden: true), new TagLabel("y", "a")]);

        Assert.Equal(new CustomTagVerdict(CustomTagCheck.Duplicate, "y"), verdict);
    }
}
