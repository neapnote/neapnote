using Neapnote.Core.Modules;
using Neapnote.Core.Platform;

namespace Neapnote.Core.Entries;

/// <summary>
/// One recorded module entry on a calendar day. Only <see cref="Id"/>, <see cref="Day"/>, <see cref="Module"/>
/// and the timestamps are stored unencrypted; the payload is encrypted.
/// </summary>
public sealed record Entry
{
    public required Guid Id { get; init; }

    public required DateOnly Day { get; init; }

    public required DateTimeOffset CreatedUtc { get; init; }

    public required DateTimeOffset UpdatedUtc { get; init; }

    public required ModulePayload Payload { get; init; }

    public ModuleId Module => Payload.Module;

    public static Entry Create(DateOnly day, ModulePayload payload, IClock clock)
    {
        var now = clock.UtcNow;
        return new Entry
        {
            Id = Guid.CreateVersion7(now),
            Day = day,
            CreatedUtc = now,
            UpdatedUtc = now,
            Payload = payload,
        };
    }

    public Entry WithPayload(ModulePayload payload, IClock clock)
    {
        if (payload.Module != Module)
        {
            throw new ArgumentException("The payload belongs to a different module.", nameof(payload));
        }

        return this with { Payload = payload, UpdatedUtc = clock.UtcNow };
    }
}
