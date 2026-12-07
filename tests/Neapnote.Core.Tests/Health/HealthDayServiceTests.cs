using Neapnote.Core.Health;
using Neapnote.Core.Storage;
using Neapnote.Core.Tests.Fakes;
using static Neapnote.Core.Tests.Health.HealthSamples;

namespace Neapnote.Core.Tests.Health;

public class HealthDayServiceTests
{
    private static readonly DateOnly Day = new(2026, 11, 6);

    private readonly HealthValueChanges _changes = new();
    private readonly InMemoryHealthDayRepository _days;
    private readonly HealthSettingsStore _settings;
    private readonly HealthDayService _service;

    public HealthDayServiceTests()
    {
        _days = new InMemoryHealthDayRepository(_changes);
        var repository = new FakeSettingsRepository();
        repository.Values[HealthSettingsStore.SettingsKey] =
            HealthSettingsStore.SerializeSettings(HealthSettings.Defaults with { Enabled = true });
        _settings = new HealthSettingsStore(repository, _changes);
        var store = new HealthDayStore(new InMemoryHealthSampleRepository(), _days, _settings,
            new FakeClock(Utc(2026, 11, 6, 12)));
        _service = new HealthDayService(store, _changes);
    }

    [Fact]
    public async Task Switched_off_the_kept_values_are_hidden_until_switched_on_again()
    {
        _days.Days[Day] = new HealthDay(Day) { Steps = new HealthValue(3619, Garmin) };
        await _settings.SaveAsync(HealthSettings.Defaults);

        Assert.True((await _service.GetDayAsync(Day)).IsEmpty);
        Assert.Single(_days.Days);

        await _settings.SaveAsync(HealthSettings.Defaults with { Enabled = true });

        Assert.Equal(3619, (await _service.GetDayAsync(Day)).Steps?.Value);
    }

    [Fact]
    public async Task The_day_comes_from_the_stored_day_values()
    {
        _days.Days[Day] = new HealthDay(Day) { Steps = new HealthValue(3619, Garmin) };

        var day = await _service.GetDayAsync(Day);

        Assert.Equal(new HealthValue(3619, Garmin), day.Steps);
    }

    [Fact]
    public async Task The_cards_of_one_day_share_one_read()
    {
        await _service.GetDayAsync(Day);
        await _service.GetDayAsync(Day);

        Assert.Equal(1, _days.RangeReads);
    }

    [Fact]
    public async Task New_values_are_read_after_a_change()
    {
        await _service.GetDayAsync(Day);

        await _days.WriteDaysAsync([new HealthDay(Day) { Steps = new HealthValue(500, Garmin) }]);
        var day = await _service.GetDayAsync(Day);

        Assert.Equal(500, day.Steps?.Value);
    }

    [Fact]
    public async Task Without_values_the_day_is_empty()
    {
        Assert.True((await _service.GetDayAsync(Day)).IsEmpty);
    }
}
