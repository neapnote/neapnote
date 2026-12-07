using System.Text;
using System.Text.Json.Nodes;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Entries;

public class PayloadSerializerTests
{
    public static TheoryData<int> SampleIndexes => new(Enumerable.Range(0, SamplePayloads.All().Count));

    [Fact]
    public void Samples_cover_every_module()
    {
        Assert.Equal(
            Enum.GetValues<ModuleId>().Order(),
            SamplePayloads.All().Select(p => p.Module).Order());
    }

    [Theory]
    [MemberData(nameof(SampleIndexes))]
    public void Payload_round_trips(int index)
    {
        var payload = SamplePayloads.All()[index];

        var serialized = PayloadSerializer.Serialize(payload);
        var restored = PayloadSerializer.Deserialize(payload.Module, serialized.Version, serialized.Utf8Json);

        Assert.IsType(payload.GetType(), restored);
        Assert.Equivalent(payload, restored, strict: true);
    }

    [Fact]
    public void Serialize_writes_the_current_version()
    {
        var serialized = PayloadSerializer.Serialize(new EnergyPayload { Overall = 3 });

        Assert.Equal(ModuleCatalog.Get(ModuleId.Energy).PayloadVersion, serialized.Version);
    }

    [Fact]
    public void Json_uses_camel_case_and_omits_missing_values()
    {
        var serialized = PayloadSerializer.Serialize(new SleepPayload { DurationMinutes = 420 });

        Assert.Equal("""{"durationMinutes":420}""", Encoding.UTF8.GetString(serialized.Utf8Json));
    }

    [Fact]
    public void Json_does_not_contain_the_module()
    {
        var json = Encoding.UTF8.GetString(PayloadSerializer.Serialize(new NotePayload()).Utf8Json);

        Assert.Equal("{}", json);
    }

    [Fact]
    public void Nested_items_are_serialized()
    {
        var payload = new SymptomsPayload { Items = [new SymptomItem { TagId = "fatigue", Intensity = 6 }] };

        var json = Encoding.UTF8.GetString(PayloadSerializer.Serialize(payload).Utf8Json);

        Assert.Equal("""{"items":[{"tagId":"fatigue","intensity":6}]}""", json);
    }

    [Fact]
    public void Unknown_properties_are_ignored()
    {
        var json = """{"overall":4,"addedLater":true}"""u8;

        var payload = PayloadSerializer.Deserialize(ModuleId.Energy, 1, json);

        Assert.Equal(new EnergyPayload { Overall = 4 }, payload);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(2)]
    public void Unsupported_versions_are_rejected(int version)
    {
        var ex = Assert.Throws<PayloadFormatException>(
            () => PayloadSerializer.Deserialize(ModuleId.Energy, version, "{}"u8));

        Assert.Equal(ModuleId.Energy, ex.Module);
        Assert.Equal(version, ex.Version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"overall":"secret-value"}""")]
    [InlineData("""{"items":[{"intensity":3}]}""")]
    public void Malformed_json_is_rejected_without_leaking_content(string json)
    {
        var module = json.Contains("items", StringComparison.Ordinal) ? ModuleId.Symptoms : ModuleId.Energy;

        var ex = Assert.Throws<PayloadFormatException>(
            () => PayloadSerializer.Deserialize(module, 1, Encoding.UTF8.GetBytes(json)));

        Assert.Null(ex.InnerException);
        Assert.DoesNotContain("secret", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_old_yes_for_fluids_and_salt_becomes_yes_for_both()
    {
        var payload = PayloadSerializer.Deserialize(ModuleId.Hydration, 1, """{"sufficient":true,"fluidMilliliters":1500}"""u8);

        Assert.Equal(new HydrationPayload { FluidSufficient = true, SaltSufficient = true, FluidMilliliters = 1500 }, payload);
    }

    [Fact]
    public void An_old_no_for_fluids_and_salt_becomes_not_recorded_because_it_does_not_say_which()
    {
        var payload = PayloadSerializer.Deserialize(ModuleId.Hydration, 1, """{"sufficient":false,"fluidMilliliters":1500}"""u8);

        Assert.Equal(new HydrationPayload { FluidMilliliters = 1500 }, payload);
    }

    [Fact]
    public void An_old_hydration_entry_without_an_answer_stays_without_one()
    {
        var payload = PayloadSerializer.Deserialize(ModuleId.Hydration, 1, """{"fluidMilliliters":1500}"""u8);

        Assert.Equal(new HydrationPayload { FluidMilliliters = 1500 }, payload);
    }

    [Fact]
    public void Older_versions_are_migrated_step_by_step()
    {
        PayloadMigration[] migrations =
        [
            new(ModuleId.Energy, 1, node => Rename(node, "general", "condition")),
            new(ModuleId.Energy, 2, node => Rename(node, "condition", "overall")),
        ];

        var payload = PayloadSerializer.Deserialize(
            ModuleId.Energy, 1, """{"general":2,"mood":7}"""u8, currentVersion: 3, migrations);

        Assert.Equal(new EnergyPayload { Overall = 2, Mood = 7 }, payload);
    }

    [Fact]
    public void Missing_migration_step_is_rejected()
    {
        PayloadMigration[] migrations = [new(ModuleId.Energy, 2, node => node)];

        Assert.Throws<PayloadFormatException>(() => PayloadSerializer.Deserialize(
            ModuleId.Energy, 1, "{}"u8, currentVersion: 3, migrations));
    }

    [Fact]
    public void Migrations_of_other_modules_are_not_applied()
    {
        PayloadMigration[] migrations = [new(ModuleId.Sleep, 1, _ => throw new InvalidOperationException())];

        Assert.Throws<PayloadFormatException>(() => PayloadSerializer.Deserialize(
            ModuleId.Energy, 1, "{}"u8, currentVersion: 2, migrations));
    }

    private static JsonNode Rename(JsonNode node, string from, string to)
    {
        var obj = node.AsObject();
        if (obj.Remove(from, out var value))
        {
            obj[to] = value;
        }

        return obj;
    }
}
