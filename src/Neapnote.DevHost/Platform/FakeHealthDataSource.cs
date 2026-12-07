using Neapnote.Core.Health;
using Neapnote.Core.Platform;

namespace Neapnote.DevHost.Platform;

/// <summary>
/// Health Connect in the browser: generated, deterministic values per day for every kind except HRV
/// (like a Garmin watch), steps from a second app on some days (source choice), a gap now and then. Nothing is granted
/// until the permission flow asks; the changes log is always empty.
/// </summary>
internal sealed class FakeHealthDataSource(IClock clock) : IHealthDataSource
{
    public const string Watch = "com.garmin.android.apps.connectmobile";
    public const string Phone = "com.example.phonesteps";

    private readonly HashSet<HealthDataKind> _granted = [];

    public HealthAvailability Availability => HealthAvailability.Available;

    public Task<IReadOnlySet<HealthDataKind>> GetGrantedKindsAsync(CancellationToken cancellationToken = default)
    {
        lock (_granted)
        {
            return Task.FromResult<IReadOnlySet<HealthDataKind>>(_granted.ToHashSet());
        }
    }

    public Task<IReadOnlySet<HealthDataKind>> RequestPermissionsAsync(IReadOnlySet<HealthDataKind> kinds,
        CancellationToken cancellationToken = default)
    {
        lock (_granted)
        {
            _granted.UnionWith(kinds.Where(k => k != HealthDataKind.HeartRateVariabilityRmssd));
        }

        return GetGrantedKindsAsync(cancellationToken);
    }

    public Task<string> GetChangesTokenAsync(HealthDataKind kind, CancellationToken cancellationToken = default) =>
        Task.FromResult("fake");

    public Task<HealthPage> ReadAsync(HealthDataKind kind, DateTimeOffset fromUtc, DateTimeOffset toUtc,
        string? pageToken, CancellationToken cancellationToken = default)
    {
        var zone = clock.LocalTimeZone;
        var samples = new List<HealthSample>();
        var first = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(fromUtc, zone).DateTime);
        var last = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(toUtc, zone).DateTime);
        for (var day = first; day <= last; day = day.AddDays(1))
        {
            samples.AddRange(Generate(kind, day, zone).Where(s => s.StartUtc >= fromUtc && s.StartUtc < toUtc));
        }

        return Task.FromResult(new HealthPage(samples, null));
    }

    public Task OpenSettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <summary>Takes the permissions back at once; Android waits until the app is closed.</summary>
    public Task RevokeAccessAsync(CancellationToken cancellationToken = default)
    {
        lock (_granted)
        {
            _granted.Clear();
        }

        return Task.CompletedTask;
    }

    public string? GetSourceName(string origin) => origin switch
    {
        Watch => "Garmin Connect",
        Phone => "Phone Steps",
        _ => null,
    };

    public Task<HealthChanges> GetChangesAsync(HealthDataKind kind, string token,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new HealthChanges([], [], token, false));

    private static IEnumerable<HealthSample> Generate(HealthDataKind kind, DateOnly day, TimeZoneInfo zone)
    {
        var random = new Random(day.DayNumber * 31 + (int)kind);
        // Roughly one day in nine without the watch.
        if (day.DayNumber % 9 == 4 || kind == HealthDataKind.HeartRateVariabilityRmssd)
        {
            yield break;
        }

        DateTimeOffset At(int hour, int minute = 0) =>
            HealthDays.LocalMidnightUtc(day, zone).AddHours(hour).AddMinutes(minute);

        HealthSample Make(string origin, DateTimeOffset start, DateTimeOffset end, HealthPayload payload) =>
            new($"{kind.ToKey()}-{origin}-{start.ToUnixTimeSeconds()}", kind, origin,
                HealthDays.DayOf(kind, start, end, null, null, zone), start, end, payload);

        switch (kind)
        {
            case HealthDataKind.SleepSession:
            {
                var start = At(-1, random.Next(0, 90));
                var minute = 0;
                var stages = new List<SleepStage>();
                var cycle = new[] { SleepStageKind.Light, SleepStageKind.Deep, SleepStageKind.Light, SleepStageKind.Rem };
                var length = random.Next(330, 510);
                while (minute < length)
                {
                    var stageKind = random.Next(12) == 0 ? SleepStageKind.Awake : cycle[stages.Count % cycle.Length];
                    var stageLength = Math.Min(length - minute, stageKind == SleepStageKind.Awake ? 8 : random.Next(15, 60));
                    stages.Add(new SleepStage(start.AddMinutes(minute), start.AddMinutes(minute + stageLength), stageKind));
                    minute += stageLength;
                }

                yield return Make(Watch, start, start.AddMinutes(length), new HealthPayload { Stages = stages });
                break;
            }

            case HealthDataKind.Steps:
                for (var hour = 7; hour < 22; hour++)
                {
                    yield return Make(Watch, At(hour), At(hour, 59), new HealthPayload { Value = random.Next(0, 900) });
                }

                if (day.DayNumber % 4 == 0)
                {
                    yield return Make(Phone, At(12), At(13), new HealthPayload { Value = random.Next(500, 3000) });
                }

                break;
            case HealthDataKind.ExerciseSession when random.Next(3) == 0:
                yield return Make(Watch, At(10, 30), At(10, 30).AddMinutes(random.Next(10, 50)),
                    new HealthPayload { ExerciseType = 79 });
                break;
            case HealthDataKind.Distance:
                yield return Make(Watch, At(8), At(21), new HealthPayload { Value = random.Next(500, 5000) });
                break;
            case HealthDataKind.ElevationGained:
                yield return Make(Watch, At(8), At(21), new HealthPayload { Value = random.Next(0, 60) });
                break;
            case HealthDataKind.FloorsClimbed:
                yield return Make(Watch, At(8), At(21), new HealthPayload { Value = random.Next(0, 12) });
                break;
            case HealthDataKind.ActiveCaloriesBurned:
                yield return Make(Watch, At(8), At(21), new HealthPayload { Value = random.Next(80, 600) });
                break;
            case HealthDataKind.HeartRate:
            {
                var points = Enumerable.Range(0, 24 * 4)
                    .Select(i => new HealthPoint(At(0).AddMinutes(15 * i),
                        i is >= 40 and < 44 ? random.Next(100, 145) : random.Next(55, 95)))
                    .ToList();
                yield return Make(Watch, points[0].TimeUtc, points[^1].TimeUtc, new HealthPayload { Points = points });
                break;
            }

            case HealthDataKind.RestingHeartRate:
                yield return Make(Watch, At(6), At(6), new HealthPayload { Value = random.Next(54, 68) });
                break;
            case HealthDataKind.Hydration when day.DayNumber % 3 == 0:
                yield return Make(Watch, At(9), At(9), new HealthPayload { Value = 0.25 * random.Next(2, 9) });
                break;
            case HealthDataKind.Nutrition:
            case HealthDataKind.WheelchairPushes:
            default:
                // No food app, no wheelchair: these stay empty, as on most devices.
                break;
        }
    }
}
