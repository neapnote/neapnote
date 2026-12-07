using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;

namespace Neapnote.Core.CheckIn;

public enum CopyStatus
{
    Copied,

    /// <summary>The module has no "as yesterday" (several entries per day).</summary>
    NotSupported,

    NothingToCopy,

    /// <summary>The card already holds values; they are never overwritten.</summary>
    TargetNotEmpty,
}

public sealed record CopyResult(CopyStatus Status, ModulePayload? Payload);

/// <summary>
/// "As yesterday" per card: fills an empty module from the day before, never overwrites.
/// Hidden tags are left out; when nothing remains there is nothing to copy.
/// </summary>
public sealed class YesterdayCopier(ModuleEntryService entries, IAppSettingsService settings, IClock clock)
{
    public static bool IsSupported(ModuleId module) =>
        ModuleCatalog.Get(module) is { Cardinality: Cardinality.OnePerDay, SupportsCopy: true };

    /// <summary>Whether the button should be offered: supported, the card is empty and the previous day has values.</summary>
    public async Task<bool> CanCopyAsync(DateOnly day, ModuleId module, CancellationToken cancellationToken = default) =>
        (await PrepareAsync(day, module, requireEmptyTarget: true, cancellationToken)).Status == CopyStatus.Copied;

    /// <summary>
    /// Whether the previous day has something to copy, whatever the card holds now. A card that is emptied again
    /// can offer the button once more.
    /// </summary>
    public async Task<bool> HasSourceAsync(DateOnly day, ModuleId module, CancellationToken cancellationToken = default) =>
        (await PrepareAsync(day, module, requireEmptyTarget: false, cancellationToken)).Status == CopyStatus.Copied;

    public async Task<CopyResult> CopyAsync(DateOnly day, ModuleId module, CancellationToken cancellationToken = default)
    {
        var prepared = await PrepareAsync(day, module, requireEmptyTarget: true, cancellationToken);
        if (prepared.Status != CopyStatus.Copied)
        {
            return prepared;
        }

        await entries.SaveAsync(day, prepared.Payload!, cancellationToken);
        return prepared;
    }

    private async Task<CopyResult> PrepareAsync(
        DateOnly day, ModuleId module, bool requireEmptyTarget, CancellationToken cancellationToken)
    {
        if (!IsSupported(module) || CheckInDay.Previous(day) is not { } previousDay)
        {
            return new CopyResult(CopyStatus.NotSupported, null);
        }

        if (requireEmptyTarget)
        {
            var target = await entries.GetAsync(day, module, cancellationToken);
            if (target is not null && !target.Payload.IsEmpty())
            {
                return new CopyResult(CopyStatus.TargetNotEmpty, null);
            }
        }

        var source = await entries.GetAsync(previousDay, module, cancellationToken);
        if (source is null || source.Payload.IsEmpty())
        {
            return new CopyResult(CopyStatus.NothingToCopy, null);
        }

        await settings.EnsureLoadedAsync(cancellationToken);
        var payload = WithoutHiddenTags(source.Payload, module)
            .ForDay(previousDay, day, clock.LocalTimeZone, clock.UtcNow);
        return payload.IsEmpty()
            ? new CopyResult(CopyStatus.NothingToCopy, null)
            : new CopyResult(CopyStatus.Copied, payload);
    }

    private ModulePayload WithoutHiddenTags(ModulePayload payload, ModuleId module) =>
        ModuleCatalog.Get(module).Fields
            .SelectMany(f => f.SubFields.Prepend(f))
            .Where(f => f.Type == FieldType.TagSet)
            .Aggregate(payload, (current, field) =>
                current.WithoutTags(field.Key, id => settings.Current.IsTagHidden(module, field.Key, id)));
}
