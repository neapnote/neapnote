using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Entries;

public class PayloadTagRenameTests
{
    private const string FileTag = "c:11111111111111111111111111111111";
    private const string DeviceTag = "c:22222222222222222222222222222222";

    private static string Rename(string id) => id == FileTag ? DeviceTag : id;

    [Fact]
    public void Symptom_items_get_the_new_id_and_keep_their_intensity()
    {
        var payload = new SymptomsPayload
        {
            Items = [new SymptomItem { TagId = "fatigue", Intensity = 3 }, new SymptomItem { TagId = FileTag, Intensity = 5 }],
        };

        var renamed = (SymptomsPayload)payload.WithTagsRenamed("items", Rename);

        Assert.Equal(["fatigue", DeviceTag], renamed.Items!.Select(i => i.TagId));
        Assert.Equal(5, renamed.Items![1].Intensity);
        Assert.Empty(renamed.GetInvalidFields());
    }

    [Fact]
    public void A_rename_onto_a_tag_already_in_the_list_keeps_the_first_item()
    {
        var payload = new MedicationPayload
        {
            Items =
            [
                new MedicationItem { TagId = DeviceTag, DoseNote = "first" },
                new MedicationItem { TagId = FileTag, DoseNote = "second" },
            ],
        };

        var renamed = (MedicationPayload)payload.WithTagsRenamed("items", Rename);

        var item = Assert.Single(renamed.Items!);
        Assert.Equal("first", item.DoseNote);
        Assert.Empty(renamed.GetInvalidFields());
    }

    [Fact]
    public void Movement_and_nutrition_rename_their_tag_fields()
    {
        var movement = new MovementPayload { Activities = [new ActivityItem { TagId = FileTag, DurationMinutes = 20 }] };
        var nutrition = new NutritionPayload { Tags = [FileTag, "coffee"] };

        var movedActivities = ((MovementPayload)movement.WithTagsRenamed("activities", Rename)).Activities!;
        Assert.Equal(DeviceTag, Assert.Single(movedActivities).TagId);
        Assert.Equal(20, movedActivities[0].DurationMinutes);
        Assert.Equal([DeviceTag, "coffee"], ((NutritionPayload)nutrition.WithTagsRenamed("tags", Rename)).Tags!);
    }

    [Fact]
    public void Pain_renames_kinds_within_each_region()
    {
        var payload = new PainPayload
        {
            Regions =
            [
                new PainRegion { RegionId = "head", Intensity = Intensity.Moderate, Kinds = [FileTag, DeviceTag] },
                new PainRegion { RegionId = "neck", Intensity = 2 },
            ],
        };

        var renamed = (PainPayload)payload.WithTagsRenamed("kinds", Rename);

        Assert.Equal([DeviceTag], renamed.Regions![0].Kinds!);
        Assert.Same(payload.Regions[1], renamed.Regions[1]);
    }

    [Fact]
    public void Nothing_to_rename_returns_the_same_payload()
    {
        var symptoms = new SymptomsPayload { Items = [new SymptomItem { TagId = "fatigue" }] };
        var pain = new PainPayload { Regions = [new PainRegion { RegionId = "head", Kinds = ["dull"] }] };
        var energy = new EnergyPayload();

        Assert.Same(symptoms, symptoms.WithTagsRenamed("items", Rename));
        Assert.Same(pain, pain.WithTagsRenamed("kinds", Rename));
        Assert.Same(symptoms, symptoms.WithTagsRenamed("other", _ => DeviceTag));
        Assert.Same(energy, energy.WithTagsRenamed("items", _ => DeviceTag));
    }
}
