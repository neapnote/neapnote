using Neapnote.Core.Health;
using Neapnote.Core.Settings;
using Neapnote.DevTools.Seed;

namespace Neapnote.DevTools.Tests;

/// <summary>The seed writes Health Connect day values, never over raw values or stored values.</summary>
public class SeedHealthTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 31, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 10, 31);

    private readonly InMemoryEntryRepository _entries = new();
    private readonly InMemoryHealthDayRepository _days = new();
    private readonly CoverageOnlySampleRepository _samples = new();
    private readonly InMemorySettingsRepository _settingsRepository = new();
    private readonly HealthSettingsStore _healthSettings;
    private readonly SeedWriter _writer;

    public SeedHealthTests()
    {
        var clock = new FakeClock(Now, TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));
        _healthSettings = new HealthSettingsStore(_settingsRepository);
        _writer = new SeedWriter(_entries, new AppSettingsService(_settingsRepository, clock), clock, _days, _samples, _healthSettings);
    }

    [Fact]
    public async Task Every_day_gets_values_and_health_connect_stays_as_it_was()
    {
        var result = await _writer.WriteAsync(30, 1, replaceExisting: false, enableAllModules: true);

        Assert.Equal(30, result.HealthDaysWritten);
        Assert.Equal(30, _days.Days.Count);
        Assert.All(_days.Days.Values, d => Assert.NotNull(d.Sleep));
        Assert.All(_days.Days.Values, d => Assert.NotNull(d.RestingHeartRate));
        Assert.False(result.HealthEnabled);
        Assert.False(await _healthSettings.IsEnabledAsync());
    }

    [Fact]
    public async Task Covered_kinds_and_stored_values_are_left_alone()
    {
        await _healthSettings.SaveAsync(HealthSettings.Defaults with { Enabled = true });
        _samples.Covered.Add((Today, HealthDataKind.Steps));
        var stored = new HealthDay(Today.AddDays(-1)) { RestingHeartRate = new HealthValue(55, "watch") };
        _days.Days[stored.Day] = stored;

        var result = await _writer.WriteAsync(30, 1, replaceExisting: false, enableAllModules: true);

        Assert.True(result.HealthEnabled);
        Assert.Null(_days.Days[Today].Steps);
        Assert.NotNull(_days.Days[Today].RestingHeartRate);
        Assert.Equal(new HealthValue(55, "watch"), _days.Days[stored.Day].RestingHeartRate);
        Assert.Equal(SeedHealth.Origin, _days.Days[stored.Day].Steps!.Origin);
    }

    [Fact]
    public void The_values_follow_the_own_ones_and_are_deterministic()
    {
        var options = new SeedOptions(Now, TimeZoneInfo.Utc, 60, 4);
        var entries = SeedGenerator.Generate(options, SeedTags.Custom.Select((t, i) => (t.Name, Id: "c:" + (i + 1).ToString("x32")))
            .ToDictionary(x => x.Name, x => x.Id)).Entries;

        var first = SeedHealth.Generate(options, entries);
        var again = SeedHealth.Generate(options, entries);

        Assert.Equal(60, first.Count);
        // The stages are a dictionary (compared by reference); everything else by value.
        Assert.Equal(first.Select(d => d with { Sleep = null }), again.Select(d => d with { Sleep = null }));
        Assert.Equal(first.Select(d => d.Sleep!.Asleep), again.Select(d => d.Sleep!.Asleep));
        var sleep = entries.Where(e => e.Payload is Neapnote.Core.Entries.SleepPayload { DurationMinutes: not null })
            .ToDictionary(e => e.Day, e => ((Neapnote.Core.Entries.SleepPayload)e.Payload).DurationMinutes!.Value);
        var close = first.Where(d => sleep.ContainsKey(d.Day))
            .Count(d => Math.Abs(d.Sleep!.Asleep.TotalMinutes - sleep[d.Day]) <= 60);
        Assert.True(close >= sleep.Count * 0.95, $"{close} of {sleep.Count}");
    }
}
