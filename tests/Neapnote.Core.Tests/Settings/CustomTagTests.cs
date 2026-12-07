using Neapnote.Core.CheckIn;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.Settings;

public class CustomTagTests
{
    private readonly FakeSettingsRepository _repository = new();

    private AppSettingsService CreateService() =>
        new(_repository, new FakeClock(new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero)));

    [Fact]
    public async Task Added_tag_is_stored_and_survives_a_new_instance()
    {
        var first = CreateService();
        var result = await first.AddCustomTagAsync(ModuleId.Symptoms, "items", "  Ohrensausen ", []);

        var second = CreateService();
        await second.EnsureLoadedAsync();

        Assert.Equal(CustomTagCheck.Valid, result.Check);
        var tag = Assert.Single(second.Current.CustomTagsFor(ModuleId.Symptoms, "items"));
        Assert.Equal("Ohrensausen", tag.Label);
        Assert.Equal(result.Tag!.Id, tag.Id);
        Assert.Empty(second.Current.CustomTagsFor(ModuleId.Nutrition, "tags"));
    }

    [Fact]
    public async Task Duplicates_of_custom_and_reserved_labels_are_rejected_without_writing()
    {
        var service = CreateService();
        await service.AddCustomTagAsync(ModuleId.Symptoms, "items", "Ohrensausen", []);
        var writes = _repository.Writes;

        var custom = await service.AddCustomTagAsync(ModuleId.Symptoms, "items", "ohrensausen", []);
        var reserved = await service.AddCustomTagAsync(ModuleId.Symptoms, "items", "Müdigkeit", [new TagLabel("fatigue", "müdigkeit")]);

        Assert.Equal(CustomTagCheck.Duplicate, custom.Check);
        Assert.Equal(CustomTagCheck.Duplicate, reserved.Check);
        Assert.Null(custom.Tag);
        Assert.Equal(writes, _repository.Writes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_empty_label_is_reported_as_empty_without_writing(string label)
    {
        var service = CreateService();
        await service.EnsureLoadedAsync();
        var writes = _repository.Writes;

        var result = await service.AddCustomTagAsync(ModuleId.Symptoms, "items", label, []);

        Assert.Equal(CustomTagCheck.Empty, result.Check);
        Assert.Null(result.Tag);
        Assert.Equal(writes, _repository.Writes);
    }

    [Fact]
    public async Task The_same_label_is_allowed_in_another_field()
    {
        var service = CreateService();
        await service.AddCustomTagAsync(ModuleId.Symptoms, "items", "Kaffee", []);

        var result = await service.AddCustomTagAsync(ModuleId.Nutrition, "tags", "Kaffee", []);

        Assert.Equal(CustomTagCheck.Valid, result.Check);
    }

    [Fact]
    public async Task A_field_that_is_not_a_tag_set_is_rejected()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.AddCustomTagAsync(ModuleId.Energy, "overall", "x", []));
    }

    [Fact]
    public async Task Unreadable_stored_value_yields_no_tags()
    {
        _repository.Values[AppSettingsService.CustomTagsKey] = "{not json";
        var service = CreateService();

        await service.EnsureLoadedAsync();

        Assert.Empty(service.Current.CustomTags);
    }

    [Fact]
    public async Task Invalid_stored_tags_are_skipped()
    {
        _repository.Values[AppSettingsService.CustomTagsKey] =
            """[{"id":"c:0123456789abcdef0123456789abcdef","module":"symptoms","fieldKey":"items","label":"Ok"},""" +
            """{"id":"bad","module":"symptoms","fieldKey":"items","label":"Nope"},""" +
            """{"id":"c:fedcba9876543210fedcba9876543210","module":"unknown","fieldKey":"items","label":"Nope"}]""";
        var service = CreateService();

        await service.EnsureLoadedAsync();

        Assert.Equal("Ok", Assert.Single(service.Current.CustomTags).Label);
    }

    [Theory]
    [InlineData("", CustomTagCheck.Empty)]
    [InlineData("   ", CustomTagCheck.Empty)]
    [InlineData("Ohr", CustomTagCheck.Valid)]
    [InlineData("1234567890123456789012345678901234567890", CustomTagCheck.Valid)]
    [InlineData("12345678901234567890123456789012345678901", CustomTagCheck.TooLong)]
    public void Length_rules(string label, CustomTagCheck expected)
    {
        Assert.Equal(expected, CustomTagRules.Check(label, []));
    }

    [Fact]
    public void Inner_whitespace_is_collapsed_before_comparing()
    {
        Assert.Equal("a b", CustomTagRules.Normalize("  a \t  b "));
        Assert.Equal(CustomTagCheck.Duplicate, CustomTagRules.Check("a   b", ["A B"]));
    }

    [Fact]
    public async Task A_description_is_stored_trimmed_and_survives_a_new_instance()
    {
        var first = CreateService();
        await first.AddCustomTagAsync(ModuleId.Symptoms, "items", "Tinnitus", [], "  Ein Pfeifen im Ohr.  ");

        var second = CreateService();
        await second.EnsureLoadedAsync();

        Assert.Equal("Ein Pfeifen im Ohr.", Assert.Single(second.Current.CustomTags).Description);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_description_means_none(string? description)
    {
        var service = CreateService();

        var result = await service.AddCustomTagAsync(ModuleId.Symptoms, "items", "Tinnitus", [], description);

        Assert.Null(result.Tag!.Description);
    }

    [Fact]
    public async Task A_description_over_the_limit_is_rejected_without_writing()
    {
        var service = CreateService();

        var result = await service.AddCustomTagAsync(
            ModuleId.Symptoms, "items", "Tinnitus", [], new string('x', CustomTagRules.MaxDescriptionLength + 1));

        Assert.Equal(CustomTagCheck.DescriptionTooLong, result.Check);
        Assert.Null(result.Tag);
        Assert.Equal(0, _repository.Writes);
    }

    [Fact]
    public async Task A_description_at_the_limit_is_accepted()
    {
        var service = CreateService();

        var result = await service.AddCustomTagAsync(
            ModuleId.Symptoms, "items", "Tinnitus", [], new string('x', CustomTagRules.MaxDescriptionLength));

        Assert.Equal(CustomTagCheck.Valid, result.Check);
    }

    [Fact]
    public async Task Tags_stored_before_descriptions_existed_have_none()
    {
        _repository.Values[AppSettingsService.CustomTagsKey] =
            """[{"id":"c:0123456789abcdef0123456789abcdef","module":"symptoms","fieldKey":"items","label":"Ok"}]""";
        var service = CreateService();

        await service.EnsureLoadedAsync();

        Assert.Null(Assert.Single(service.Current.CustomTags).Description);
    }
}
