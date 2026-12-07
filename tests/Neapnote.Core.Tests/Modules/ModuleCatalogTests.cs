using System.Reflection;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Modules;

public class ModuleCatalogTests
{
    public static TheoryData<ModuleId> AllModules => new(Enum.GetValues<ModuleId>());

    [Fact]
    public void Every_module_id_has_exactly_one_definition()
    {
        var ids = ModuleCatalog.All.Select(m => m.Id).ToList();

        Assert.Equal(Enum.GetValues<ModuleId>().Order(), ids.Order());
    }

    [Theory]
    [MemberData(nameof(AllModules))]
    public void Module_key_round_trips(ModuleId module)
    {
        Assert.True(ModuleKeys.TryParse(module.ToKey(), out var parsed));
        Assert.Equal(module, parsed);
    }

    [Fact]
    public void Module_keys_are_unique_lowercase_identifiers()
    {
        var keys = ModuleCatalog.All.Select(m => m.Key).ToList();

        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.All(keys, k => Assert.Matches("^[a-z]+$", k));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Energy")]
    [InlineData("unknown")]
    public void Unknown_module_keys_are_rejected(string key)
    {
        Assert.False(ModuleKeys.TryParse(key, out _));
    }

    [Theory]
    [MemberData(nameof(AllModules))]
    public void Minimal_shows_exactly_one_field_and_two_questions_for_fluids_and_salt(ModuleId module)
    {
        var definition = ModuleCatalog.Get(module);
        if (!definition.UsesDetailLevels)
        {
            return;
        }

        Assert.Equal(module == ModuleId.Hydration ? 2 : 1, definition.FieldsFor(DetailLevel.Minimal).Count());
    }

    [Theory]
    [MemberData(nameof(AllModules))]
    public void Modules_without_detail_levels_show_all_fields_at_minimal(ModuleId module)
    {
        var definition = ModuleCatalog.Get(module);
        if (definition.UsesDetailLevels)
        {
            return;
        }

        Assert.Equal(definition.Fields, definition.FieldsFor(DetailLevel.Minimal));
    }

    [Theory]
    [MemberData(nameof(AllModules))]
    public void Higher_detail_levels_include_lower_ones(ModuleId module)
    {
        var definition = ModuleCatalog.Get(module);
        var minimal = definition.FieldsFor(DetailLevel.Minimal).ToList();
        var standard = definition.FieldsFor(DetailLevel.Standard).ToList();
        var detailed = definition.FieldsFor(DetailLevel.Detailed).ToList();

        Assert.Subset(standard.ToHashSet(), minimal.ToHashSet());
        Assert.Subset(detailed.ToHashSet(), standard.ToHashSet());
        Assert.Equal(definition.Fields, detailed);
    }

    [Theory]
    [MemberData(nameof(AllModules))]
    public void Sub_fields_are_not_visible_before_their_parent(ModuleId module)
    {
        foreach (var field in ModuleCatalog.Get(module).Fields)
        {
            Assert.All(field.SubFields, sub => Assert.True(sub.MinLevel >= field.MinLevel, sub.LabelKey));
        }
    }

    [Theory]
    [MemberData(nameof(AllModules))]
    public void Payload_type_belongs_to_the_module(ModuleId module)
    {
        var definition = ModuleCatalog.Get(module);

        Assert.True(definition.PayloadType.IsSubclassOf(typeof(ModulePayload)));
        var payload = (ModulePayload)Activator.CreateInstance(definition.PayloadType)!;
        Assert.Equal(module, payload.Module);
    }

    [Theory]
    [MemberData(nameof(AllModules))]
    public void Field_keys_match_payload_properties(ModuleId module)
    {
        var definition = ModuleCatalog.Get(module);

        Assert.Equal(
            JsonPropertyNames(definition.PayloadType).Order(),
            definition.Fields.Select(f => f.Key).Order());

        foreach (var field in definition.Fields.Where(f => f.SubFields.Count > 0))
        {
            var itemType = ListItemType(definition.PayloadType, field.Key);
            var itemProperties = JsonPropertyNames(itemType).ToHashSet();

            Assert.All(field.SubFields, sub => Assert.Contains(sub.Key, itemProperties));
        }
    }

    [Theory]
    [MemberData(nameof(AllModules))]
    public void Fields_carry_the_metadata_their_type_needs(ModuleId module)
    {
        var fields = ModuleCatalog.Get(module).Fields.SelectMany(f => f.SubFields.Prepend(f));

        Assert.All(fields, field =>
        {
            switch (field.Type)
            {
                case FieldType.Scale or FieldType.EmojiScale or FieldType.Duration or FieldType.Number:
                    Assert.NotNull(field.Range);
                    break;
                case FieldType.Text:
                    Assert.NotNull(field.MaxLength);
                    break;
                case FieldType.Choice:
                    Assert.NotEmpty(field.Options);
                    break;
            }
        });
    }

    [Fact]
    public void Intensity_fields_use_the_intensity_range()
    {
        var intensityFields = ModuleCatalog.All
            .SelectMany(m => m.Fields)
            .SelectMany(f => f.SubFields)
            .Where(f => f.Key == "intensity")
            .ToList();

        Assert.Equal(2, intensityFields.Count);
        Assert.All(intensityFields, f => Assert.Equal(Intensity.Range, f.Range));
    }

    [Fact]
    public void Label_keys_follow_the_area_element_convention()
    {
        var pattern = new Regex("^[A-Z][A-Za-z0-9]*_[A-Z][A-Za-z0-9]*$");

        Assert.All(AllLabelKeys(), key => Assert.Matches(pattern, key));
    }

    [Fact]
    public void Label_keys_are_unique()
    {
        var keys = AllLabelKeys().ToList();

        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    [Fact]
    public void Catalog_item_ids_are_unique_built_in_tag_ids()
    {
        var lists = new[]
        {
            ModuleCatalog.SymptomTags, ModuleCatalog.PainKinds, ModuleCatalog.ActivityTags,
            ModuleCatalog.NutritionTags, ModuleCatalog.CyclePhases,
        };

        Assert.All(lists, list =>
        {
            Assert.All(list, item => Assert.True(TagIds.IsBuiltIn(item.Id), item.Id));
            Assert.Equal(list.Count, list.Select(i => i.Id).Distinct().Count());
        });
    }

    internal static IEnumerable<string> AllLabelKeys() =>
        ModuleCatalog.All.SelectMany(m =>
            m.Fields
                .SelectMany(f => f.SubFields.Prepend(f))
                .SelectMany(f => f.Options.Select(o => o.LabelKey).Prepend(f.LabelKey))
                .Prepend(m.LabelKey))
            .Distinct();

    private static IEnumerable<string> JsonPropertyNames(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetCustomAttribute<JsonIgnoreAttribute>() is null)
            .Select(p => char.ToLowerInvariant(p.Name[0]) + p.Name[1..]);

    private static Type ListItemType(Type payloadType, string fieldKey)
    {
        var property = payloadType.GetProperties()
            .Single(p => string.Equals(p.Name, fieldKey, StringComparison.OrdinalIgnoreCase));
        var listType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;

        Assert.True(listType.IsGenericType && listType.GetGenericTypeDefinition() == typeof(IReadOnlyList<>));
        return listType.GetGenericArguments()[0];
    }

    [Theory]
    [InlineData(ModuleId.Energy, new[] { DetailLevel.Minimal, DetailLevel.Standard })]
    [InlineData(ModuleId.Sleep, new[] { DetailLevel.Minimal, DetailLevel.Standard, DetailLevel.Detailed })]
    [InlineData(ModuleId.Pain, new[] { DetailLevel.Minimal, DetailLevel.Standard })]
    [InlineData(ModuleId.Symptoms, new[] { DetailLevel.Minimal, DetailLevel.Standard })]
    [InlineData(ModuleId.Nutrition, new[] { DetailLevel.Minimal, DetailLevel.Standard, DetailLevel.Detailed })]
    [InlineData(ModuleId.Crash, new[] { DetailLevel.Minimal })]
    [InlineData(ModuleId.Note, new[] { DetailLevel.Minimal })]
    public void Only_levels_that_differ_are_available(ModuleId module, DetailLevel[] expected)
    {
        Assert.Equal(expected, ModuleCatalog.Get(module).AvailableLevels);
    }

    [Fact]
    public void Every_available_level_shows_something_the_level_below_does_not()
    {
        foreach (var definition in ModuleCatalog.All.Where(m => m.UsesDetailLevels))
        {
            foreach (var level in definition.AvailableLevels.Skip(1))
            {
                var visible = (DetailLevel l) => definition.Fields.SelectMany(f => f.SubFields.Prepend(f)).Count(f => f.IsVisibleAt(l));
                var hasMoreFields = visible(level) > visible(level - 1);
                var hasIntensity = level == DetailLevel.Standard
                    && definition.Fields.Any(f => f.SubFields.Any(s => s.Key == "intensity"));
                Assert.True(hasMoreFields || hasIntensity, $"{definition.Key} offers {level} without a difference");
            }
        }
    }

    [Fact]
    public void Help_keys_follow_the_label_keys()
    {
        Assert.Equal("ModuleHelp_Sleep", ModuleCatalog.Get(ModuleId.Sleep).HelpKey);
        Assert.Equal("SymptomsTagHelp_BrainFog", ModuleCatalog.SymptomTags.Single(t => t.Id == "brainFog").HelpKey);
        Assert.Equal("CyclePhaseHelp_Luteal", ModuleCatalog.CyclePhases.Single(t => t.Id == "luteal").HelpKey);
    }

    [Fact]
    public void Fields_added_at_a_level_are_the_ones_that_first_appear_there()
    {
        var sleep = ModuleCatalog.Get(ModuleId.Sleep);
        var pain = ModuleCatalog.Get(ModuleId.Pain);

        Assert.Empty(sleep.FieldsAddedAt(DetailLevel.Minimal));
        Assert.Equal(["durationMinutes"], sleep.FieldsAddedAt(DetailLevel.Standard).Select(f => f.Key));
        Assert.Equal(["awakenings"], sleep.FieldsAddedAt(DetailLevel.Detailed).Select(f => f.Key));
        Assert.Equal(["kinds"], pain.FieldsAddedAt(DetailLevel.Standard).Select(f => f.Key));
        Assert.Empty(ModuleCatalog.Get(ModuleId.Note).FieldsAddedAt(DetailLevel.Standard));
    }

    [Fact]
    public void The_intensity_switches_to_a_slider_at_standard_for_modules_with_intensity()
    {
        Assert.True(ModuleCatalog.Get(ModuleId.Symptoms).SwitchesIntensityToSliderAt(DetailLevel.Standard));
        Assert.True(ModuleCatalog.Get(ModuleId.Pain).SwitchesIntensityToSliderAt(DetailLevel.Standard));
        Assert.False(ModuleCatalog.Get(ModuleId.Symptoms).SwitchesIntensityToSliderAt(DetailLevel.Minimal));
        Assert.False(ModuleCatalog.Get(ModuleId.Symptoms).SwitchesIntensityToSliderAt(DetailLevel.Detailed));
        Assert.False(ModuleCatalog.Get(ModuleId.Energy).SwitchesIntensityToSliderAt(DetailLevel.Standard));
    }
}
