using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Entries;

public class PayloadValidationTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);

    public static TheoryData<ModulePayload> EmptyPayloads => new(
        ModuleCatalog.All.Select(m => (ModulePayload)Activator.CreateInstance(m.PayloadType)!)
            .Where(p => p is not CrashPayload));

    [Theory]
    [MemberData(nameof(EmptyPayloads))]
    public void Empty_payloads_are_valid(ModulePayload payload)
    {
        Assert.Empty(payload.GetInvalidFields());
    }

    [Fact]
    public void Fully_filled_payloads_are_valid()
    {
        Assert.All(SamplePayloads.All(), p => Assert.Empty(p.GetInvalidFields()));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void Emoji_scale_accepts_one_to_five(int value, bool valid)
    {
        var payload = new EnergyPayload { Overall = value };

        Assert.Equal(valid, payload.GetInvalidFields().Count == 0);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public void Scale_accepts_zero_to_ten(int value, bool valid)
    {
        var payload = new StrainPayload { Cognitive = value };

        Assert.Equal(valid, payload.GetInvalidFields().Count == 0);
    }

    [Fact]
    public void Invalid_fields_are_reported_by_path()
    {
        var payload = new SymptomsPayload
        {
            Items =
            [
                new SymptomItem { TagId = "fatigue", Intensity = Intensity.Mild },
                new SymptomItem { TagId = "brainFog", Intensity = 11 },
            ],
        };

        Assert.Equal(["items[1].intensity"], payload.GetInvalidFields());
    }

    [Fact]
    public void Duplicate_tags_are_invalid()
    {
        var payload = new SymptomsPayload
        {
            Items = [new SymptomItem { TagId = "fatigue" }, new SymptomItem { TagId = "fatigue" }],
        };

        Assert.Equal(["items"], payload.GetInvalidFields());
    }

    [Fact]
    public void Malformed_tag_ids_are_invalid()
    {
        var payload = new NutritionPayload { Tags = ["coffee", "Not A Tag"] };

        Assert.Equal(["tags"], payload.GetInvalidFields());
    }

    [Fact]
    public void Body_regions_must_be_built_in_ids()
    {
        var payload = new PainPayload { Regions = [new PainRegion { RegionId = TagIds.NewCustomId() }] };

        Assert.Equal(["regions"], payload.GetInvalidFields());
    }

    [Theory]
    [InlineData("leftKnee")]
    [InlineData("kneeleft")]
    [InlineData("knee")]
    [InlineData("toe")]
    public void Body_regions_must_be_in_the_catalog(string regionId)
    {
        var payload = new PainPayload { Regions = [new PainRegion { RegionId = regionId }] };

        Assert.Equal(["regions"], payload.GetInvalidFields());
    }

    [Fact]
    public void Body_regions_may_not_repeat()
    {
        var payload = new PainPayload
        {
            Regions = [new PainRegion { RegionId = "kneeLeft" }, new PainRegion { RegionId = "kneeLeft", Intensity = 3 }],
        };

        Assert.Equal(["regions"], payload.GetInvalidFields());
    }

    [Fact]
    public void Unknown_cycle_phase_is_invalid()
    {
        Assert.Equal(["phase"], new CyclePayload { Phase = "spring" }.GetInvalidFields());
    }

    [Fact]
    public void Crash_needs_a_start()
    {
        Assert.Equal(["startUtc"], new CrashPayload().GetInvalidFields());
    }

    [Fact]
    public void Crash_end_before_start_is_invalid()
    {
        var payload = new CrashPayload { StartUtc = Start, EndUtc = Start.AddMinutes(-1) };

        Assert.Equal(["endUtc"], payload.GetInvalidFields());
    }

    [Fact]
    public void Timestamps_must_be_utc()
    {
        var payload = new CrashPayload { StartUtc = new DateTimeOffset(2026, 10, 1, 10, 0, 0, TimeSpan.FromHours(2)) };

        Assert.Equal(["startUtc"], payload.GetInvalidFields());
    }

    [Fact]
    public void Texts_have_a_maximum_length()
    {
        Assert.Empty(new NotePayload { Text = new string('x', TextLimits.Note) }.GetInvalidFields());
        Assert.Equal(["text"], new NotePayload { Text = new string('x', TextLimits.Note + 1) }.GetInvalidFields());
    }

    [Fact]
    public void A_dose_note_is_short()
    {
        MedicationPayload With(int length) =>
            new() { Items = [new MedicationItem { TagId = "c:0123456789abcdef0123456789abcdef", DoseNote = new string('x', length) }] };

        Assert.Empty(With(TextLimits.DoseNote).GetInvalidFields());
        Assert.Equal(["items[0].doseNote"], With(TextLimits.DoseNote + 1).GetInvalidFields());
    }

    [Fact]
    public void Invalid_field_paths_never_contain_values()
    {
        var secret = new string('s', TextLimits.DoseNote + 1);
        var payload = new MedicationPayload { Items = [new MedicationItem { TagId = "c:x", DoseNote = secret }] };

        var invalid = payload.GetInvalidFields();

        Assert.Equal(["items", "items[0].doseNote"], invalid);
        Assert.DoesNotContain(invalid, path => path.Contains(secret, StringComparison.Ordinal));
    }
}
