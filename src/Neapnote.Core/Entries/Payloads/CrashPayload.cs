using System.Text.Json.Serialization;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

/// <summary>
/// A crash (PEM episode). The entry's day is the local day of <see cref="StartUtc"/>; a crash without
/// <see cref="EndUtc"/> is ongoing.
/// </summary>
public sealed record CrashPayload : ModulePayload
{
    [JsonIgnore]
    public override ModuleId Module => ModuleId.Crash;

    public DateTimeOffset? StartUtc { get; init; }

    public DateTimeOffset? EndUtc { get; init; }

    public int? Severity { get; init; }

    /// <summary>What preceded the crash, in the person's own words.</summary>
    public string? SuspectedTrigger { get; init; }

    public override bool IsEmpty() => StartUtc is null && EndUtc is null && Severity is null && string.IsNullOrWhiteSpace(SuspectedTrigger);

    private protected override void Validate(PayloadValidator validator)
    {
        validator.Required("startUtc", StartUtc);
        validator.Utc("startUtc", StartUtc);
        validator.Utc("endUtc", EndUtc);
        validator.NotBefore("endUtc", EndUtc, StartUtc);
        validator.Range("severity", Severity, ValueRanges.Scale);
        validator.MaxLength("suspectedTrigger", SuspectedTrigger, TextLimits.Short);
    }
}
