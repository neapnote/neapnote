using System.Text;
using Neapnote.Core.Health;
using static Neapnote.Core.Tests.Health.HealthSamples;

namespace Neapnote.Core.Tests.Health;

public class HealthDaySerializerTests
{
    private static readonly DateOnly Day = new(2026, 11, 6);

    [Fact]
    public void Every_value_survives_a_round_trip()
    {
        var day = new HealthDay(Day)
        {
            Sleep = new SleepSummary(TimeSpan.FromMinutes(432.5), TimeSpan.FromMinutes(459),
                new Dictionary<SleepStageKind, TimeSpan>
                {
                    [SleepStageKind.Deep] = TimeSpan.FromMinutes(80),
                    [SleepStageKind.Awake] = TimeSpan.FromTicks(1),
                },
                Utc(2026, 11, 5, 22), Utc(2026, 11, 6, 6, 39), Garmin),
            Steps = new HealthValue(3619, Garmin),
            WheelchairPushes = new HealthValue(12, Other),
            ActiveMinutes = new HealthValue(45.5, Garmin),
            Distance = new HealthValue(2345.6, Garmin),
            ElevationGained = new HealthValue(12.3, Garmin),
            FloorsClimbed = new HealthValue(4, Garmin),
            ActiveCalories = new HealthValue(321.4, Garmin),
            NutritionCalories = new HealthValue(1800, Other),
            Hydration = new HealthValue(1.6, Garmin),
            RestingHeartRate = new HealthValue(58, Garmin),
            HrvMean = new HealthValue(41.2, Other),
            MaxHeartRate = new HealthValue(141, Garmin),
        };

        var read = HealthDaySerializer.Deserialize(Day, HealthDaySerializer.Serialize(day));

        Assert.Equal(day with { Sleep = null }, read with { Sleep = null });
        Assert.Equal(day.Sleep!.Asleep, read.Sleep!.Asleep);
        Assert.Equal(day.Sleep.InBed, read.Sleep.InBed);
        Assert.Equal(day.Sleep.StartUtc, read.Sleep.StartUtc);
        Assert.Equal(day.Sleep.EndUtc, read.Sleep.EndUtc);
        Assert.Equal(day.Sleep.Origin, read.Sleep.Origin);
        Assert.Equal(day.Sleep.Stages.OrderBy(p => p.Key), read.Sleep.Stages.OrderBy(p => p.Key));
    }

    [Fact]
    public void A_sleep_without_stages_stays_without_stages()
    {
        var day = new HealthDay(Day)
        {
            Sleep = new SleepSummary(TimeSpan.FromHours(7), TimeSpan.FromHours(7), new Dictionary<SleepStageKind, TimeSpan>(),
                Utc(2026, 11, 5, 23), Utc(2026, 11, 6, 6), Garmin),
        };

        var read = HealthDaySerializer.Deserialize(Day, HealthDaySerializer.Serialize(day));

        Assert.False(read.Sleep!.HasStages);
    }

    [Fact]
    public void The_day_is_not_part_of_the_json()
    {
        var json = Encoding.UTF8.GetString(HealthDaySerializer.Serialize(new HealthDay(Day) { Steps = new HealthValue(1, Garmin) }));

        Assert.DoesNotContain("2026", json);
    }

    [Theory]
    [InlineData("""{"v":2}""")]
    [InlineData("""{"v":0}""")]
    [InlineData("""not json""")]
    [InlineData("""null""")]
    public void Unreadable_or_newer_json_is_rejected_without_its_content(string json)
    {
        var ex = Assert.Throws<HealthPayloadFormatException>(() => HealthDaySerializer.Deserialize(Day, Encoding.UTF8.GetBytes(json)));
        Assert.DoesNotContain("not json", ex.Message);
    }
}
