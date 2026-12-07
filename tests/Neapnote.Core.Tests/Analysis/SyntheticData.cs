using Neapnote.Core.Analysis;
using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Analysis;

/// <summary>
/// Synthetic diaries for the analysis tests: a realistic module choice (energy, sleep, strain, movement, nutrition,
/// hydration, crash, optionally Health Connect) with gaps. Every value comes from its own latent series, so without an
/// effect nothing is connected with the crashes.
/// </summary>
/// <param name="Phi">AR(1) coefficient of every latent series (0 = independent days).</param>
/// <param name="CrashRate">Chance per free day that a crash begins.</param>
/// <param name="Clustered">After a crash the rate is three times as high for 7 days.</param>
/// <param name="PushRate">Chance of a day with poor sleep and high strain (the built-in effect, if <see cref="EffectChance"/> > 0).</param>
/// <param name="EffectChance">Chance that a crash begins two days after such a day.</param>
/// <param name="SymptomsAndPain">
/// Symptoms and pain on recorded days, in episodes and without any link to crashes, from a random stream of their own:
/// the other values (and so every hint test) stay exactly as without them.
/// </param>
internal sealed record SyntheticOptions(
    int Seed,
    int Days = 365,
    double Phi = 0,
    double CrashRate = 1 / 30.0,
    bool Clustered = false,
    double PushRate = 0,
    double EffectChance = 0,
    bool Health = true,
    double MissingDays = 0.08,
    bool SymptomsAndPain = false);

internal static class SyntheticData
{
    public static readonly DateTimeOffset Now = new(2026, 6, 30, 20, 0, 0, TimeSpan.Zero);

    public static readonly IReadOnlySet<ModuleId> Modules = new HashSet<ModuleId>
    {
        ModuleId.Energy, ModuleId.Sleep, ModuleId.Strain, ModuleId.Movement, ModuleId.Nutrition, ModuleId.Hydration,
        ModuleId.Crash,
    };

    public static AnalysisInput Build(SyntheticOptions o)
    {
        var random = new Random(o.Seed);
        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        var first = today.AddDays(-(o.Days - 1));
        var series = new Latent(random, o.Phi, 24);
        var entries = new List<Entry>();
        var health = new List<HealthDay>();

        var crashUntil = -1;      // last day index of the running crash
        var boostUntil = -1;      // clustered: higher rate up to this day
        var forcedStart = -1;     // effect: a crash begins on this day
        var episodes = new Episodes(new Random(o.Seed * 7919 + 13));

        for (var i = 0; i < o.Days; i++)
        {
            var day = first.AddDays(i);
            var z = series.Next();
            var push = o.PushRate > 0 && random.NextDouble() < o.PushRate;
            var missing = random.NextDouble() < o.MissingDays;
            var inCrash = i <= crashUntil;

            if (!missing)
            {
                Add(entries, day, random, new EnergyPayload
                {
                    Overall = Scale5(z[0]), Energy = Scale10(z[1]), Mood = Scale10(z[2]),
                });
                Add(entries, day, random, new SleepPayload
                {
                    Quality = push ? 1 + random.Next(2) : Scale5(z[3]),
                    DurationMinutes = (int)Math.Clamp(420 + 60 * z[4], 180, 720),
                    Awakenings = (int)Math.Clamp(Math.Round(2 + 1.2 * z[5]), 0, 8),
                });
                Add(entries, day, random, new StrainPayload
                {
                    Overall = push ? 8 + random.Next(3) : Scale10(z[6]),
                    Physical = Scale10(z[7]), Cognitive = Scale10(z[8]), Emotional = Scale10(z[9]),
                });
                var activities = new List<ActivityItem>();
                if (z[10] > 0)
                {
                    activities.Add(new ActivityItem { TagId = "walking" });
                }

                if (z[11] > 0.5)
                {
                    activities.Add(new ActivityItem { TagId = "stretching" });
                }

                Add(entries, day, random, new MovementPayload
                {
                    Rating = Scale5(z[12]), Activities = activities.Count > 0 ? activities : null,
                });
                var tags = new List<string>();
                if (z[13] > -0.25)
                {
                    tags.Add("coffee");
                }

                if (z[14] > 1.28)
                {
                    tags.Add("alcohol");
                }

                if (z[15] > 0.84)
                {
                    tags.Add("histamineRich");
                }

                Add(entries, day, random, new NutritionPayload { Tags = tags.Count > 0 ? tags : null, MealCount = 3 });
                Add(entries, day, random, new HydrationPayload { FluidSufficient = z[16] > -0.25, SaltSufficient = z[17] > 0 });
            }

            var (symptoms, pain) = episodes.Next();
            if (o.SymptomsAndPain && !missing)
            {
                if (symptoms.Count > 0)
                {
                    Add(entries, day, episodes.Random, new SymptomsPayload { Items = symptoms });
                }

                if (pain.Count > 0)
                {
                    Add(entries, day, episodes.Random, new PainPayload { Regions = pain });
                }
            }

            if (o.Health && random.NextDouble() < 0.9)
            {
                health.Add(new HealthDay(day)
                {
                    Sleep = new SleepSummary(TimeSpan.FromMinutes(Math.Clamp(400 + 50 * z[18], 120, 720)),
                        TimeSpan.FromMinutes(480), new Dictionary<SleepStageKind, TimeSpan>(), Now, Now, "watch"),
                    Steps = new HealthValue(Math.Max(0, Math.Round(4000 + 1500 * z[19])), "watch"),
                    RestingHeartRate = new HealthValue(Math.Round(62 + 4 * z[20]), "watch"),
                    HrvMean = new HealthValue(Math.Round(35 + 8 * z[21], 1), "watch"),
                    ActiveMinutes = new HealthValue(Math.Max(0, Math.Round(20 + 12 * z[22])), "watch"),
                });
            }

            // Crashes: never two at once; the recovery days are free again.
            if (!inCrash)
            {
                var rate = o.Clustered && i <= boostUntil ? o.CrashRate * 3 : o.CrashRate;
                if (i == forcedStart || random.NextDouble() < rate)
                {
                    var length = 1 + random.Next(4);
                    var start = new DateTimeOffset(day.ToDateTime(new TimeOnly(10 + random.Next(8), 0)), TimeSpan.Zero);
                    var end = start.AddDays(length - 1).AddHours(4);
                    var crash = new CrashPayload { StartUtc = start, EndUtc = end <= Now ? end : null, Severity = 6 };
                    entries.Add(Entry(day, random, crash, start));
                    crashUntil = i + length - 1;
                    boostUntil = crashUntil + 7;
                }
            }

            if (push && random.NextDouble() < o.EffectChance)
            {
                forcedStart = i + 2;
            }
        }

        var modules = o.SymptomsAndPain ? Modules.Append(ModuleId.Symptoms).Append(ModuleId.Pain).ToHashSet() : Modules;
        return new AnalysisInput(Now, TimeZoneInfo.Utc, entries, health, modules, HeartEnabled: true);
    }

    private static int Scale5(double z) => (int)Math.Clamp(Math.Round(3 + 1.1 * z), 1, 5);

    private static int Scale10(double z) => (int)Math.Clamp(Math.Round(5 + 2 * z), 0, 10);

    private static void Add(List<Entry> entries, DateOnly day, Random random, ModulePayload payload) =>
        entries.Add(Entry(day, random, payload, new DateTimeOffset(day.ToDateTime(new TimeOnly(20, 0)), TimeSpan.Zero)));

    private static Entry Entry(DateOnly day, Random random, ModulePayload payload, DateTimeOffset created)
    {
        var bytes = new byte[16];
        random.NextBytes(bytes);
        return new Entry { Id = new Guid(bytes), Day = day, CreatedUtc = created, UpdatedUtc = created, Payload = payload };
    }

    /// <summary>
    /// Symptoms and pain in episodes: each is an on/off chain with a given share of days and mean episode length.
    /// Symptoms: fatigue 50 %, brain fog 20 %, an own symptom 20 %, dizziness 5 % (episodes of 3 days on average);
    /// pain on 30 % of days (episodes of 2 days) at 1–4 places. Strength 3–9.
    /// </summary>
    private sealed class Episodes(Random random)
    {
        public const string OwnSymptom = "c:00000000000000000000000000000002";

        private static readonly (string Id, double Share, double Length)[] Symptoms =
        [
            ("fatigue", 0.50, 3), ("brainFog", 0.20, 3), (OwnSymptom, 0.20, 3), ("dizziness", 0.05, 3),
        ];

        private const double PainShare = 0.30;
        private const double PainLength = 2;

        private readonly bool[] _on = new bool[Symptoms.Length + 1];

        public Random Random => random;

        public (List<SymptomItem> Symptoms, List<PainRegion> Pain) Next()
        {
            var items = new List<SymptomItem>();
            for (var i = 0; i < Symptoms.Length; i++)
            {
                if (Step(i, Symptoms[i].Share, Symptoms[i].Length))
                {
                    items.Add(new SymptomItem { TagId = Symptoms[i].Id, Intensity = 3 + random.Next(7) });
                }
            }

            var regions = new List<PainRegion>();
            if (Step(Symptoms.Length, PainShare, PainLength))
            {
                foreach (var region in BodyRegions.All.OrderBy(_ => random.Next()).Take(1 + random.Next(4)))
                {
                    regions.Add(new PainRegion { RegionId = region.Id, Intensity = 3 + random.Next(7) });
                }
            }

            return (items, regions);
        }

        /// <summary>On/off with the stationary share <paramref name="share"/> and mean episode length <paramref name="length"/>.</summary>
        private bool Step(int index, double share, double length)
        {
            var (start, stop) = (share / (length * (1 - share)), 1 / length);
            _on[index] = random.NextDouble() < (_on[index] ? 1 - stop : start);
            return _on[index];
        }
    }

    /// <summary>Independent standard normal AR(1) series with stationary variance 1.</summary>
    private sealed class Latent(Random random, double phi, int count)
    {
        private readonly double[] _state = Enumerable.Range(0, count).Select(_ => Gaussian(random)).ToArray();

        public double[] Next()
        {
            var scale = Math.Sqrt(1 - phi * phi);
            for (var k = 0; k < _state.Length; k++)
            {
                _state[k] = phi * _state[k] + scale * Gaussian(random);
            }

            return (double[])_state.Clone();
        }

        private static double Gaussian(Random r)
        {
            var u1 = 1 - r.NextDouble();
            var u2 = r.NextDouble();
            return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
        }
    }
}
