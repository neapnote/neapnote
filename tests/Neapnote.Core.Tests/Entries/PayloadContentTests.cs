using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Entries;

public class PayloadContentTests
{
    public static TheoryData<ModulePayload> EmptyPayloads =>
    [
        new EnergyPayload(),
        new SleepPayload(),
        new PainPayload { Regions = [] },
        new SymptomsPayload { Items = [] },
        new StrainPayload(),
        new MovementPayload { Activities = [] },
        new NutritionPayload { Tags = [] },
        new HydrationPayload(),
        new MedicationPayload(),
        new CyclePayload(),
        new CrashPayload(),
        new NotePayload { Text = "  " },
    ];

    [Theory]
    [MemberData(nameof(EmptyPayloads))]
    public void Payloads_without_values_are_empty(ModulePayload payload)
    {
        Assert.True(payload.IsEmpty());
    }

    [Fact]
    public void Sample_payloads_are_not_empty()
    {
        Assert.All(SamplePayloads.All(), p => Assert.False(p.IsEmpty()));
    }

    [Fact]
    public void A_zero_value_is_not_empty()
    {
        Assert.False(new StrainPayload { Overall = 0 }.IsEmpty());
        Assert.False(new HydrationPayload { FluidSufficient = false }.IsEmpty());
    }

    [Fact]
    public void Tag_ids_are_read_from_the_tag_set_field()
    {
        var symptoms = new SymptomsPayload
        {
            Items = [new SymptomItem { TagId = "fatigue" }, new SymptomItem { TagId = "c:0123456789abcdef0123456789abcdef" }],
        };
        var pain = new PainPayload
        {
            Regions = [new PainRegion { RegionId = "head", Kinds = ["dull"] }, new PainRegion { RegionId = "neck", Kinds = ["joint"] }],
        };

        Assert.Equal(["fatigue", "c:0123456789abcdef0123456789abcdef"], symptoms.TagIdsOf("items"));
        Assert.Empty(symptoms.TagIdsOf("other"));
        Assert.Equal(["dull", "joint"], pain.TagIdsOf("kinds"));
        Assert.Empty(new EnergyPayload { Overall = 3 }.TagIdsOf("overall"));
    }
}
