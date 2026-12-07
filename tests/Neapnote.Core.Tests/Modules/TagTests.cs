using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Modules;

public class TagTests
{
    [Fact]
    public void New_custom_ids_are_valid_and_distinct()
    {
        var a = TagIds.NewCustomId();
        var b = TagIds.NewCustomId();

        Assert.True(TagIds.IsCustom(a));
        Assert.False(TagIds.IsBuiltIn(a));
        Assert.NotEqual(a, b);
    }

    [Theory]
    [InlineData("fatigue", true)]
    [InlineData("brainFog", true)]
    [InlineData("c:0123456789abcdef0123456789abcdef", true)]
    [InlineData("", false)]
    [InlineData("Fatigue", false)]
    [InlineData("brain fog", false)]
    [InlineData("c:", false)]
    [InlineData("c:0123456789ABCDEF0123456789ABCDEF", false)]
    [InlineData("c:01234567-89ab-cdef-0123-456789abcdef", false)]
    public void Tag_id_format_is_checked(string id, bool expected)
    {
        Assert.Equal(expected, TagIds.IsValid(id));
    }

    [Theory]
    [InlineData(ModuleId.Symptoms, "items")]
    [InlineData(ModuleId.Pain, "kinds")]
    [InlineData(ModuleId.Movement, "activities")]
    [InlineData(ModuleId.Nutrition, "tags")]
    [InlineData(ModuleId.Medication, "items")]
    public void Custom_tags_can_be_created_for_tag_sets(ModuleId module, string fieldKey)
    {
        var tag = CustomTag.Create(module, fieldKey, "  Label  ");

        Assert.True(TagIds.IsCustom(tag.Id));
        Assert.Equal(module, tag.Module);
        Assert.Equal(fieldKey, tag.FieldKey);
        Assert.Equal("Label", tag.Label);
    }

    [Theory]
    [InlineData(ModuleId.Energy, "overall")]
    [InlineData(ModuleId.Pain, "regions")]
    [InlineData(ModuleId.Cycle, "phase")]
    [InlineData(ModuleId.Symptoms, "unknown")]
    public void Custom_tags_are_rejected_for_other_fields(ModuleId module, string fieldKey)
    {
        Assert.Throws<ArgumentException>(() => CustomTag.Create(module, fieldKey, "Label"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Custom_tags_need_a_label(string label)
    {
        Assert.ThrowsAny<ArgumentException>(() => CustomTag.Create(ModuleId.Symptoms, "items", label));
    }
}
