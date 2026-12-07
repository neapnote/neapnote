using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.DevTools.Seed;

/// <summary>
/// What to generate. The same options (and the same custom tag ids) always give the same plan.
/// </summary>
/// <param name="Now">The current instant; nothing is generated after it.</param>
/// <param name="Zone">The local time zone that maps instants to calendar days.</param>
/// <param name="Days">How many days up to and including today.</param>
/// <param name="Seed">Seeds all random streams.</param>
/// <param name="Modifiers">
/// Hooks that change the generated days before they become entries. The analysis tests use this to build data with a
/// known effect; by default there is none, so the data carries no pattern between features and crashes.
/// </param>
/// <param name="SpreadCrashes">
/// Besides the fixed crashes of the last months, one crash about every 20–40 days over the older part of the range
/// (for the analysis, which needs crashes over a long time).
/// </param>
public sealed record SeedOptions(
    DateTimeOffset Now,
    TimeZoneInfo Zone,
    int Days = 120,
    int Seed = 1,
    IReadOnlyList<Func<SeedDay, SeedDay>>? Modifiers = null,
    bool SpreadCrashes = false);

/// <summary>The payloads generated for one day (not the crashes), before they are turned into entries.</summary>
/// <param name="CrashStarts">The local days on which the plan's crashes begin, so a modifier can build a known effect.</param>
public sealed record SeedDay(
    DateOnly Day, int Index, IReadOnlyDictionary<ModuleId, ModulePayload> Payloads, IReadOnlySet<DateOnly> CrashStarts);

/// <summary>The entries to store, ready to save.</summary>
public sealed record SeedPlan(IReadOnlyList<Entry> Entries);
