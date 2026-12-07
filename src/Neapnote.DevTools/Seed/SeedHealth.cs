using Neapnote.Core.Entries;
using Neapnote.Core.Health;

namespace Neapnote.DevTools.Seed;

/// <summary>
/// Health Connect day values for the sample data: they follow the own values or are noise,
/// never coupled to strain or crashes, so the built-in effect stays the only planted one. Sleep from the own sleep
/// duration (the watch measures every night), steps and active minutes from the movement duration, fluid from the own
/// amount; resting pulse, HRV, maximum pulse and kcal are AR(1) noise. Pure and deterministic.
/// </summary>
public static class SeedHealth
{
    public const string Origin = "dev.neapnote.seed";

    private const int Stream = 200;
    private const double Phi = 0.5;

    public static IReadOnlyList<HealthDay> Generate(SeedOptions options, IReadOnlyList<Entry> entries)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(options.Now, options.Zone).DateTime);
        var first = today.AddDays(-(options.Days - 1));
        var latest = entries.Where(e => e.Module is not Core.Modules.ModuleId.Crash and not Core.Modules.ModuleId.Note)
            .GroupBy(e => (e.Payload.GetType(), e.Day))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.UpdatedUtc).First().Payload);
        T? Own<T>(DateOnly day) where T : ModulePayload => latest.GetValueOrDefault((typeof(T), day)) as T;

        var ownSleep = latest.Values.OfType<SleepPayload>().Select(s => s.DurationMinutes).OfType<int>().ToList();
        var usualSleep = ownSleep.Count > 0 ? ownSleep.Average() : 420;
        var r = new Random(SeedGenerator.StreamSeed(options.Seed, Stream, 0));
        var noise = new double[5];
        var result = new List<HealthDay>();

        for (var day = first; day <= today; day = day.AddDays(1))
        {
            for (var i = 0; i < noise.Length; i++)
            {
                noise[i] = Phi * noise[i] + Math.Sqrt(1 - Phi * Phi) * Normal(r);
            }

            var asleep = Own<SleepPayload>(day)?.DurationMinutes is { } own
                ? own + 20 * Normal(r)
                : usualSleep + 50 * Normal(r);
            asleep = Math.Round(Math.Clamp(asleep, 120, 720));
            var bedtime = new DateTimeOffset(day.AddDays(-1).ToDateTime(new TimeOnly(22, 30)), TimeSpan.Zero);
            var inBed = TimeSpan.FromMinutes(asleep + 25);

            var moved = Own<MovementPayload>(day)?.Activities?.Select(a => a.DurationMinutes).OfType<int>().ToList();
            double? movedMinutes = moved is { Count: > 0 } ? moved.Sum() : null;
            var steps = movedMinutes is { } m ? 2500 + 70 * m + 600 * Normal(r) : 3200 + 1200 * Normal(r);
            double? activeMinutes = movedMinutes is { } am ? Math.Max(0, am + 6 * Normal(r)) : null;
            double? litres = Own<HydrationPayload>(day)?.FluidMilliliters is { } ml
                ? Math.Max(0, ml / 1000.0 + 0.15 * Normal(r))
                : null;

            result.Add(new HealthDay(day)
            {
                Sleep = new SleepSummary(TimeSpan.FromMinutes(asleep), inBed,
                    new Dictionary<SleepStageKind, TimeSpan>(), bedtime, bedtime + inBed, Origin),
                Steps = Value(Math.Max(0, Math.Round(steps))),
                ActiveMinutes = activeMinutes is { } a ? Value(Math.Round(a)) : null,
                Hydration = litres is { } l ? Value(Math.Round(l, 3)) : null,
                RestingHeartRate = Value(Math.Round(62 + 4 * noise[0])),
                HrvMean = Value(Math.Round(35 + 8 * noise[1], 1)),
                MaxHeartRate = Value(Math.Round(125 + 15 * noise[2])),
                ActiveCalories = Value(Math.Max(0, Math.Round(300 + 120 * noise[3]))),
                NutritionCalories = Value(Math.Max(0, Math.Round(1900 + 250 * noise[4]))),
            });
        }

        return result;
    }

    private static HealthValue Value(double value) => new(value, Origin);

    private static double Normal(Random r) =>
        Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
}
