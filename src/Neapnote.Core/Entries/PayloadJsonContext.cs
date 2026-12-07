using System.Text.Json.Serialization;

namespace Neapnote.Core.Entries;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(EnergyPayload))]
[JsonSerializable(typeof(SleepPayload))]
[JsonSerializable(typeof(PainPayload))]
[JsonSerializable(typeof(SymptomsPayload))]
[JsonSerializable(typeof(StrainPayload))]
[JsonSerializable(typeof(MovementPayload))]
[JsonSerializable(typeof(NutritionPayload))]
[JsonSerializable(typeof(HydrationPayload))]
[JsonSerializable(typeof(MedicationPayload))]
[JsonSerializable(typeof(CyclePayload))]
[JsonSerializable(typeof(CrashPayload))]
[JsonSerializable(typeof(NotePayload))]
internal sealed partial class PayloadJsonContext : JsonSerializerContext;
