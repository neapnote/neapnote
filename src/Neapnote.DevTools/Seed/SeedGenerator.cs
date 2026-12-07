using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.DevTools.Seed;

/// <summary>
/// Builds sample data: plausible values for every module and detail level, with gaps (days and fields that were not
/// recorded), crashes of several shapes, and own and hidden tags. Pure and deterministic. Values are drawn per module
/// and day from separate random streams and do not depend on the crashes, so there is no built-in effect between
/// features and crashes (that comes only through <see cref="SeedOptions.Modifiers"/>).
/// </summary>
public static class SeedGenerator
{
    private const int IdStream = 100;
    private const int GapStream = 101;
    private const int SpreadCrashStream = 102;

    private static readonly string[] Notes =
    [
        "Quiet day at home.", "Short walk in the afternoon.", "Visitors in the evening.", "Rested a lot.",
    ];

    private static readonly string[] DoseNotes = ["morning", "evening", "with food", "1 tablet"];

    /// <param name="customTagIds">The ids of the tags in <see cref="SeedTags.Custom"/>, by name.</param>
    public static SeedPlan Generate(SeedOptions options, IReadOnlyDictionary<string, string> customTagIds)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Days, 1);
        foreach (var tag in SeedTags.Custom)
        {
            if (!customTagIds.ContainsKey(tag.Name))
            {
                throw new ArgumentException("An id for a custom tag of the seed is missing.", nameof(customTagIds));
            }
        }

        var zone = options.Zone;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(options.Now, zone).DateTime);
        var first = today.AddDays(-(options.Days - 1));
        var ids = new Random(StreamSeed(options.Seed, IdStream, 0));
        var entries = new List<Entry>();
        var crashes = Crashes(today, options)
            .Concat(options.SpreadCrashes ? SpreadCrashes(today, first, options) : [])
            .ToList();
        var crashStarts = crashes
            .Select(c => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(c.StartUtc!.Value, zone).DateTime))
            .ToHashSet();

        for (var i = 0; i < options.Days; i++)
        {
            var day = first.AddDays(i);
            var context = new DayContext(options, customTagIds, day, i);
            var payloads = Payloads(context);
            var seedDay = new SeedDay(day, i, payloads, crashStarts);
            foreach (var modifier in options.Modifiers ?? [])
            {
                seedDay = modifier(seedDay);
            }

            var created = Min(LocalTime.ToUtc(day, new TimeOnly(20, 0), zone), options.Now);
            foreach (var payload in seedDay.Payloads.Values.OrderBy(p => p.Module))
            {
                entries.Add(NewEntry(ids, day, created, payload));
            }
        }

        foreach (var crash in crashes)
        {
            var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(crash.StartUtc!.Value, zone).DateTime);
            if (day >= first)
            {
                entries.Add(NewEntry(ids, day, crash.StartUtc.Value, crash));
            }
        }

        return new SeedPlan(entries.OrderBy(e => e.Day).ThenBy(e => e.Module).ToList());
    }

    private static Entry NewEntry(Random ids, DateOnly day, DateTimeOffset created, ModulePayload payload)
    {
        var bytes = new byte[16];
        ids.NextBytes(bytes);
        return new Entry
        {
            Id = new Guid(bytes),
            Day = day,
            CreatedUtc = created,
            UpdatedUtc = created,
            Payload = payload,
        };
    }

    private sealed record DayContext(SeedOptions Options, IReadOnlyDictionary<string, string> Tags, DateOnly Day, int Index)
    {
        public DetailLevel Level =>
            Index < Options.Days / 3 ? DetailLevel.Minimal
            : Index < Options.Days * 2 / 3 ? DetailLevel.Standard
            : DetailLevel.Detailed;

        /// <summary>Hidden tags only occur in the older part of the data.</summary>
        public bool HiddenTagsInUse => Index < Options.Days * 6 / 10;

        public bool IsToday => Index == Options.Days - 1;

        public Random Stream(ModuleId module) =>
            new(StreamSeed(Options.Seed, (int)module + 1, Index));

        public string Tag(string name) => Tags[name];
    }

    private static Dictionary<ModuleId, ModulePayload> Payloads(DayContext c)
    {
        var result = new Dictionary<ModuleId, ModulePayload>();
        var days = c.Options.Days;
        var gaps = new Random(StreamSeed(c.Options.Seed, GapStream, c.Index));
        var blockStart = days * 45 / 100;
        var wholeDayMissing = !c.IsToday && (c.Index % 13 == 7 || (c.Index >= blockStart && c.Index < blockStart + 5));
        var skips = Enum.GetValues<ModuleId>().ToDictionary(m => m, _ => gaps.NextDouble() < 0.1);

        foreach (var module in Enum.GetValues<ModuleId>().Where(m => m != ModuleId.Crash))
        {
            var rng = c.Stream(module);
            var payload = Build(module, c, rng);
            if (wholeDayMissing || (skips[module] && !c.IsToday) || payload.IsEmpty())
            {
                continue;
            }

            result[module] = payload;
        }

        return result;
    }

    private static ModulePayload Build(ModuleId module, DayContext c, Random r) => module switch
    {
        ModuleId.Energy => Energy(c, r),
        ModuleId.Sleep => Sleep(c, r),
        ModuleId.Pain => Pain(c, r),
        ModuleId.Symptoms => Symptoms(c, r),
        ModuleId.Strain => Strain(c, r),
        ModuleId.Movement => Movement(c, r),
        ModuleId.Nutrition => Nutrition(c, r),
        ModuleId.Hydration => Hydration(c, r),
        ModuleId.Medication => Medication(c, r),
        ModuleId.Cycle => Cycle(c, r),
        ModuleId.Note => Note(r),
        _ => throw new ArgumentOutOfRangeException(nameof(module)),
    };

    private static EnergyPayload Energy(DayContext c, Random r)
    {
        var wave = Math.Sin(c.Index / 5.0);
        var overall = Math.Clamp(3 + (int)Math.Round(1.4 * wave + (r.NextDouble() - 0.5) * 1.6), 1, 5);
        var energy = Maybe(r, 0.85, () => Math.Clamp(5 + (int)Math.Round(3 * wave + r.Next(-2, 3)), 0, 10));
        var mood = Maybe(r, 0.8, () => Math.Clamp(6 + r.Next(-3, 4), 0, 10));
        var standard = c.Level >= DetailLevel.Standard;
        return new EnergyPayload { Overall = overall, Energy = standard ? energy : null, Mood = standard ? mood : null };
    }

    private static SleepPayload Sleep(DayContext c, Random r)
    {
        var quality = Maybe(r, 0.9, () => Math.Clamp(3 + r.Next(-2, 3), 1, 5)) ?? 3;
        var duration = Maybe(r, 0.85, () => 300 + r.Next(0, 25) * 15);
        var awakenings = Maybe(r, 0.8, () => r.Next(0, 6));
        return new SleepPayload
        {
            Quality = quality,
            DurationMinutes = c.Level >= DetailLevel.Standard ? duration : null,
            Awakenings = c.Level >= DetailLevel.Detailed ? awakenings : null,
        };
    }

    private static readonly (string Region, string[] Kinds)[] PainSpots =
    [
        ("head", ["headache", "dull"]),
        ("neck", ["dull", "muscle", "joint"]),
        ("lowerBack", ["dull", "muscle", "joint", "tingling"]),
        ("shoulderRight", ["muscle", "burning", "dull"]),
        ("kneeLeft", ["joint", "stabbing", "dull"]),
    ];

    private static PainPayload Pain(DayContext c, Random r)
    {
        var regions = new List<PainRegion>();
        var present = r.NextDouble() < 0.5;
        foreach (var (region, kinds) in PainSpots)
        {
            var chosen = r.NextDouble() < 0.3;
            var strength = Strength(r, c.Level, 5);
            var kind = kinds[r.Next(kinds.Length)];
            if (kind == "tingling" && !c.HiddenTagsInUse)
            {
                kind = "dull";
            }

            if (present && chosen)
            {
                regions.Add(new PainRegion
                {
                    RegionId = region,
                    Intensity = strength,
                    Kinds = c.Level >= DetailLevel.Standard ? [kind] : null,
                });
            }
        }

        return new PainPayload { Regions = regions.Count == 0 ? null : regions };
    }

    private static SymptomsPayload Symptoms(DayContext c, Random r)
    {
        var pool = new List<(string Id, double Chance)>
        {
            ("fatigue", 0.7), ("brainFog", 0.35), ("palpitations", 0.15), ("dizziness", 0.2),
            ("sensorySensitivity", 0.25), ("nausea", 0.1), (c.Tag(SeedTags.Tinnitus), 0.2),
        };
        if (c.HiddenTagsInUse)
        {
            pool.Add(("soreThroat", 0.15));
            pool.Add((c.Tag(SeedTags.NightSweats), 0.2));
        }

        var items = new List<SymptomItem>();
        foreach (var (id, chance) in pool)
        {
            var picked = r.NextDouble() < chance;
            var strength = Strength(r, c.Level, 5);
            var rated = r.NextDouble() < 0.9;
            if (picked)
            {
                items.Add(new SymptomItem { TagId = id, Intensity = rated ? strength : null });
            }
        }

        return new SymptomsPayload { Items = items.Count == 0 ? null : items };
    }

    private static StrainPayload Strain(DayContext c, Random r)
    {
        int Value() => Math.Clamp(5 + (int)Math.Round(2.5 * Math.Sin(c.Index / 7.0 + 1)) + r.Next(-2, 3), 0, 10);
        var overall = Value();
        var physical = Maybe(r, 0.85, Value);
        var cognitive = Maybe(r, 0.85, Value);
        var emotional = Maybe(r, 0.8, Value);
        var standard = c.Level >= DetailLevel.Standard;
        return new StrainPayload
        {
            Overall = overall,
            Physical = standard ? physical : null,
            Cognitive = standard ? cognitive : null,
            Emotional = standard ? emotional : null,
        };
    }

    private static MovementPayload Movement(DayContext c, Random r)
    {
        var rating = Maybe(r, 0.9, () => Math.Clamp(3 + r.Next(-2, 3), 1, 5));
        var pool = new (string Id, double Chance)[]
        {
            ("walking", 0.5), ("stretching", 0.3), ("household", 0.3), ("cycling", 0.08), (c.Tag(SeedTags.Yoga), 0.15),
        };
        var activities = new List<ActivityItem>();
        foreach (var (id, chance) in pool)
        {
            var picked = r.NextDouble() < chance;
            var minutes = Maybe(r, 0.85, () => 10 + r.Next(0, 23) * 5);
            if (picked)
            {
                activities.Add(new ActivityItem { TagId = id, DurationMinutes = minutes });
            }
        }

        return new MovementPayload
        {
            Rating = rating,
            Activities = c.Level >= DetailLevel.Standard && activities.Count > 0 ? activities : null,
        };
    }

    private static NutritionPayload Nutrition(DayContext c, Random r)
    {
        var pool = new List<(string Id, double Chance)> { ("coffee", 0.6), ("alcohol", 0.1), ("histamineRich", 0.2) };
        if (c.HiddenTagsInUse)
        {
            pool.Add(("sugar", 0.3));
            pool.Add((c.Tag(SeedTags.OatMilk), 0.3));
        }

        var tags = pool.Where(p => r.NextDouble() < p.Chance).Select(p => p.Id).ToList();
        var meals = Maybe(r, 0.85, () => r.Next(2, 5));
        var lastMeal = Maybe(r, 0.8, () => r.Next(0, 150));
        DateTimeOffset? lastMealUtc = null;
        if (lastMeal is { } minutes && c.Level >= DetailLevel.Detailed)
        {
            var at = LocalTime.ToUtc(c.Day, new TimeOnly(18, 0).AddMinutes(minutes), c.Options.Zone);
            lastMealUtc = at <= c.Options.Now ? at : null;
        }

        return new NutritionPayload
        {
            Tags = tags.Count == 0 ? null : tags,
            MealCount = c.Level >= DetailLevel.Standard ? meals : null,
            LastMealUtc = lastMealUtc,
        };
    }

    private static HydrationPayload Hydration(DayContext c, Random r)
    {
        var fluidSufficient = r.NextDouble() < 0.9 ? r.NextDouble() < 0.6 : (bool?)null;
        var saltSufficient = r.NextDouble() < 0.9 ? r.NextDouble() < 0.6 : (bool?)null;
        var fluid = Maybe(r, 0.8, () => 250 * r.Next(4, 13));
        return new HydrationPayload
        {
            FluidSufficient = fluidSufficient,
            SaltSufficient = saltSufficient,
            FluidMilliliters = c.Level >= DetailLevel.Standard ? fluid : null,
        };
    }

    private static MedicationPayload Medication(DayContext c, Random r)
    {
        var pool = new List<(string Id, double Chance)>
        {
            (c.Tag(SeedTags.Magnesium), 0.8), (c.Tag(SeedTags.VitaminD), 0.8),
        };
        if (c.HiddenTagsInUse)
        {
            pool.Add((c.Tag(SeedTags.Iron), 0.5));
        }

        var items = new List<MedicationItem>();
        foreach (var (id, chance) in pool)
        {
            var picked = r.NextDouble() < chance;
            var note = DoseNotes[r.Next(DoseNotes.Length)];
            var noted = r.NextDouble() < 0.6;
            if (picked)
            {
                items.Add(new MedicationItem
                {
                    TagId = id,
                    DoseNote = c.Level >= DetailLevel.Standard && noted ? note : null,
                });
            }
        }

        return new MedicationPayload { Items = items.Count == 0 ? null : items };
    }

    private static CyclePayload Cycle(DayContext c, Random r)
    {
        var dayOfCycle = (c.Index + 3) % 28;
        var phase = dayOfCycle switch { < 5 => "menstrual", < 12 => "follicular", < 16 => "ovulation", _ => "luteal" };
        var knowsBleeding = r.NextDouble() < 0.8;
        var knowsPhase = r.NextDouble() < 0.8;
        return new CyclePayload
        {
            Menstruating = knowsBleeding ? dayOfCycle < 5 : null,
            Phase = c.Level >= DetailLevel.Standard && knowsPhase ? phase : null,
        };
    }

    private static NotePayload Note(Random r)
    {
        var present = r.NextDouble() < 0.14;
        var text = Notes[r.Next(Notes.Length)];
        return new NotePayload { Text = present ? text : null };
    }

    /// <summary>
    /// Crashes of several shapes, relative to today: more than one day, two on a day, one ending exactly at local
    /// midnight, one crossing midnight shortly, one reaching into the last 90 days from before, and one still running.
    /// </summary>
    private static IEnumerable<CrashPayload> Crashes(DateOnly today, SeedOptions o)
    {
        DateTimeOffset At(int daysAgo, int hour, int minute) =>
            LocalTime.ToUtc(today.AddDays(-daysAgo), new TimeOnly(hour, minute), o.Zone);

        var severities = new int?[] { 6, 3, 9, 6, 3, 9, null }.AsEnumerable().GetEnumerator();
        int? NextSeverity() => severities.MoveNext() ? severities.Current : null;

        CrashPayload Crash(DateTimeOffset start, DateTimeOffset? end, string? text = null) =>
            new() { StartUtc = start, EndUtc = end, Severity = NextSeverity(), SuspectedTrigger = text };

        yield return Crash(At(105, 22, 0), At(103, 8, 0));
        yield return Crash(At(93, 20, 0), At(89, 9, 0), "Long visit the day before");
        yield return Crash(At(88, 10, 30), At(88, 15, 0));
        yield return Crash(At(88, 18, 0), At(88, 21, 0));
        yield return Crash(At(71, 14, 0), At(70, 0, 0));
        yield return Crash(At(40, 9, 0), At(37, 18, 0));
        yield return Crash(At(18, 23, 30), At(17, 2, 15));
        yield return Crash(At(2, 16, 20), null);
    }

    /// <summary>
    /// One crash of 1–3 days about every 20–40 days, from the first day up to 120 days before today, so it never meets
    /// the fixed crashes of <see cref="Crashes"/> (the oldest begins 105 days ago).
    /// </summary>
    private static IEnumerable<CrashPayload> SpreadCrashes(DateOnly today, DateOnly first, SeedOptions o)
    {
        var r = new Random(StreamSeed(o.Seed, SpreadCrashStream, 0));
        var last = today.AddDays(-120);
        for (var day = first.AddDays(5 + r.Next(15)); day <= last;)
        {
            var length = 1 + r.Next(3);
            var start = LocalTime.ToUtc(day, new TimeOnly(9 + r.Next(10), 0), o.Zone);
            var end = LocalTime.ToUtc(day.AddDays(length - 1), new TimeOnly(20, 0), o.Zone);
            yield return new CrashPayload { StartUtc = start, EndUtc = end, Severity = (1 + r.Next(3)) * 3 };
            day = day.AddDays(length + 20 + r.Next(21));
        }
    }

    private static int? Maybe(Random r, double chance, Func<int> value)
    {
        // Both draws happen every time, so one missing field does not shift the values after it.
        var present = r.NextDouble() < chance;
        var drawn = value();
        return present ? drawn : null;
    }

    /// <summary>A strength: buttons (3/6/9) at Minimal, otherwise any value 1–10.</summary>
    private static int Strength(Random r, DetailLevel level, int center)
    {
        var raw = Math.Clamp(center + r.Next(-3, 4), 1, 10);
        return level == DetailLevel.Minimal ? Intensity.ToValue(Intensity.ToBand(raw)) : raw;
    }

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    internal static int StreamSeed(int seed, int stream, int index) =>
        unchecked(((seed * 31) + stream) * 1_000_003 + index);
}
