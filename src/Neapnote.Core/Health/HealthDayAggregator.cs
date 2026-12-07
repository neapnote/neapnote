namespace Neapnote.Core.Health;

/// <summary>An aggregated value of one day and the source it comes from.</summary>
public sealed record HealthValue(double Value, string Origin);

/// <summary>The sleep of one day: all sessions that end on it, naps included.</summary>
/// <param name="Asleep">Time asleep: the asleep stages, or the whole session when the source writes no stages.</param>
/// <param name="InBed">Length of the sessions.</param>
/// <param name="Stages">Time per stage; empty without stages.</param>
public sealed record SleepSummary(
    TimeSpan Asleep,
    TimeSpan InBed,
    IReadOnlyDictionary<SleepStageKind, TimeSpan> Stages,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string Origin)
{
    public bool HasStages => Stages.Count > 0;
}

/// <summary>The Health Connect values of one day. A missing value means no data, never zero.</summary>
public sealed record HealthDay(DateOnly Day)
{
    public SleepSummary? Sleep { get; init; }

    public HealthValue? Steps { get; init; }

    public HealthValue? WheelchairPushes { get; init; }

    /// <summary>Minutes in training sessions, split at midnight, overlaps merged.</summary>
    public HealthValue? ActiveMinutes { get; init; }

    /// <summary>Metres.</summary>
    public HealthValue? Distance { get; init; }

    /// <summary>Metres.</summary>
    public HealthValue? ElevationGained { get; init; }

    public HealthValue? FloorsClimbed { get; init; }

    /// <summary>kcal burned by activity.</summary>
    public HealthValue? ActiveCalories { get; init; }

    /// <summary>kcal eaten.</summary>
    public HealthValue? NutritionCalories { get; init; }

    /// <summary>Litres.</summary>
    public HealthValue? Hydration { get; init; }

    /// <summary>bpm, lowest value of the day.</summary>
    public HealthValue? RestingHeartRate { get; init; }

    /// <summary>ms, mean of the day.</summary>
    public HealthValue? HrvMean { get; init; }

    /// <summary>bpm, highest measurement of the day.</summary>
    public HealthValue? MaxHeartRate { get; init; }

    public bool IsEmpty => this == new HealthDay(Day);
}

/// <summary>
/// Turns stored samples into day values. Pure and deterministic. Per kind and day only one source
/// counts, so duplicates from several sources are never added up.
/// </summary>
public static class HealthDayAggregator
{
    private static readonly HashSet<SleepStageKind> AsleepStages =
        [SleepStageKind.Sleeping, SleepStageKind.Light, SleepStageKind.Deep, SleepStageKind.Rem];

    /// <param name="samples">Samples of the days, plus the day before the first (training sessions can reach over midnight).</param>
    /// <param name="preferredOrigins">The resolved source per kind (<see cref="HealthSources.Resolve"/>); missing kinds pick per day.</param>
    /// <param name="zone">Zone for the day boundaries of training sessions.</param>
    public static IReadOnlyList<HealthDay> Aggregate(IEnumerable<HealthSample> samples, DateOnly from, DateOnly to,
        IReadOnlyDictionary<HealthDataKind, string> preferredOrigins, TimeZoneInfo zone)
    {
        var list = samples as IReadOnlyCollection<HealthSample> ?? samples.ToList();
        var byKind = list.GroupBy(s => s.Kind).ToDictionary(g => g.Key, g => g.ToList());
        // Grouped once: looking the day up in all samples of a kind made 90 days of heart rate quadratic.
        var byKindAndDay = list.GroupBy(s => (s.Kind, s.Day)).ToDictionary(g => g.Key, g => g.ToList());
        var days = new List<HealthDay>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            days.Add(AggregateDay(day, byKind, byKindAndDay, preferredOrigins, zone));
        }

        return days;
    }

    private static HealthDay AggregateDay(DateOnly day, Dictionary<HealthDataKind, List<HealthSample>> byKind,
        Dictionary<(HealthDataKind, DateOnly), List<HealthSample>> byKindAndDay,
        IReadOnlyDictionary<HealthDataKind, string> preferred, TimeZoneInfo zone)
    {
        List<HealthSample> OfDay(HealthDataKind kind) =>
            byKindAndDay.TryGetValue((kind, day), out var list) ? list : [];

        List<HealthSample>? Chosen(HealthDataKind kind, List<HealthSample> candidates)
        {
            if (candidates.Count == 0)
            {
                return null;
            }

            var origin = preferred.TryGetValue(kind, out var p) && candidates.Exists(s => s.Origin == p)
                ? p
                : candidates.GroupBy(s => s.Origin)
                    .OrderByDescending(g => g.Count())
                    .ThenBy(g => g.Key, StringComparer.Ordinal)
                    .First().Key;
            return candidates.Where(s => s.Origin == origin).ToList();
        }

        HealthValue? Sum(HealthDataKind kind) =>
            Chosen(kind, OfDay(kind)) is { } chosen
                ? new HealthValue(chosen.Sum(s => s.Payload.Value ?? 0), chosen[0].Origin)
                : null;

        HealthValue? Pick(HealthDataKind kind, Func<IEnumerable<double>, double> pick) =>
            Chosen(kind, OfDay(kind)) is { } chosen && chosen.Where(s => s.Payload.Value is not null).ToList() is { Count: > 0 } values
                ? new HealthValue(pick(values.Select(s => s.Payload.Value!.Value)), chosen[0].Origin)
                : null;

        return new HealthDay(day)
        {
            Sleep = Chosen(HealthDataKind.SleepSession, OfDay(HealthDataKind.SleepSession)) is { } sessions
                ? SummarizeSleep(sessions)
                : null,
            Steps = Sum(HealthDataKind.Steps),
            WheelchairPushes = Sum(HealthDataKind.WheelchairPushes),
            ActiveMinutes = ActiveMinutes(day, byKind, preferred, zone),
            Distance = Sum(HealthDataKind.Distance),
            ElevationGained = Sum(HealthDataKind.ElevationGained),
            FloorsClimbed = Sum(HealthDataKind.FloorsClimbed),
            ActiveCalories = Sum(HealthDataKind.ActiveCaloriesBurned),
            NutritionCalories = Sum(HealthDataKind.Nutrition),
            Hydration = Sum(HealthDataKind.Hydration),
            RestingHeartRate = Pick(HealthDataKind.RestingHeartRate, v => v.Min()),
            HrvMean = Pick(HealthDataKind.HeartRateVariabilityRmssd, v => v.Average()),
            MaxHeartRate = Chosen(HealthDataKind.HeartRate, OfDay(HealthDataKind.HeartRate)) is { } hr
                && hr.SelectMany(s => s.Payload.Points ?? []).ToList() is { Count: > 0 } points
                    ? new HealthValue(points.Max(p => p.Value), hr[0].Origin)
                    : null,
        };
    }

    /// <summary>
    /// Overlapping sessions of one source (a source that writes a night twice) count once: of each overlapping
    /// group only the longest session is kept.
    /// </summary>
    private static SleepSummary SummarizeSleep(List<HealthSample> sessions)
    {
        var kept = new List<HealthSample>();
        foreach (var session in sessions.OrderByDescending(s => s.EndUtc - s.StartUtc).ThenBy(s => s.StartUtc))
        {
            if (!kept.Exists(k => k.StartUtc < session.EndUtc && session.StartUtc < k.EndUtc))
            {
                kept.Add(session);
            }
        }

        var asleep = TimeSpan.Zero;
        var inBed = TimeSpan.Zero;
        var stages = new Dictionary<SleepStageKind, TimeSpan>();
        foreach (var session in kept)
        {
            inBed += session.EndUtc - session.StartUtc;
            var sessionStages = session.Payload.Stages ?? [];
            if (sessionStages.Count == 0)
            {
                asleep += session.EndUtc - session.StartUtc;
                continue;
            }

            foreach (var stage in sessionStages)
            {
                var length = stage.EndUtc - stage.StartUtc;
                stages[stage.Kind] = stages.GetValueOrDefault(stage.Kind) + length;
                if (AsleepStages.Contains(stage.Kind))
                {
                    asleep += length;
                }
            }
        }

        return new SleepSummary(asleep, inBed, stages, kept.Min(s => s.StartUtc), kept.Max(s => s.EndUtc),
            kept[0].Origin);
    }

    private static HealthValue? ActiveMinutes(DateOnly day, Dictionary<HealthDataKind, List<HealthSample>> byKind,
        IReadOnlyDictionary<HealthDataKind, string> preferred, TimeZoneInfo zone)
    {
        if (!byKind.TryGetValue(HealthDataKind.ExerciseSession, out var all))
        {
            return null;
        }

        var dayStart = HealthDays.LocalMidnightUtc(day, zone);
        var dayEnd = HealthDays.LocalMidnightUtc(day.AddDays(1), zone);
        var touching = all.Where(s => s.StartUtc < dayEnd && s.EndUtc > dayStart).ToList();
        if (touching.Count == 0)
        {
            return null;
        }

        var origin = preferred.TryGetValue(HealthDataKind.ExerciseSession, out var p) && touching.Exists(s => s.Origin == p)
            ? p
            : touching.GroupBy(s => s.Origin)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.Ordinal)
                .First().Key;

        var intervals = touching.Where(s => s.Origin == origin)
            .Select(s => (Start: Max(s.StartUtc, dayStart), End: Min(s.EndUtc, dayEnd)))
            .Where(i => i.End > i.Start)
            .OrderBy(i => i.Start)
            .ToList();
        var total = TimeSpan.Zero;
        DateTimeOffset? currentStart = null;
        var currentEnd = DateTimeOffset.MinValue;
        foreach (var (start, end) in intervals)
        {
            if (currentStart is null || start > currentEnd)
            {
                if (currentStart is { } s)
                {
                    total += currentEnd - s;
                }

                currentStart = start;
                currentEnd = end;
            }
            else if (end > currentEnd)
            {
                currentEnd = end;
            }
        }

        if (currentStart is { } last)
        {
            total += currentEnd - last;
        }

        return new HealthValue(total.TotalMinutes, origin);
    }

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
}
