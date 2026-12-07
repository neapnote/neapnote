using Neapnote.Core.Settings;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.Reminders;

public class ReminderPreferencesTests
{
    private readonly FakeSettingsRepository _repository = new();

    private AppSettingsService CreateService() =>
        new(_repository, new FakeClock(new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero)));

    [Fact]
    public async Task Settings_stored_before_the_reminder_existed_load_as_off_at_19_00()
    {
        _repository.Values["app.preferences"] =
            """{"culture":"de","theme":"Dark","font":"Nunito","largeText":false,"onboardingCompleted":true,"disclaimerAcceptedUtc":null}""";
        var service = CreateService();

        await service.EnsureLoadedAsync();

        var preferences = service.Current.Preferences;
        Assert.Equal("de", preferences.Culture);
        Assert.False(preferences.ReminderEnabled);
        Assert.Null(preferences.ReminderTime);
        Assert.Equal(new TimeOnly(19, 0), preferences.EffectiveReminderTime);
    }

    [Theory]
    [InlineData(7, 45)]
    [InlineData(0, 0)] // Must stay midnight and not turn into the default.
    public async Task Reminder_settings_survive_a_restart(int hour, int minute)
    {
        var first = CreateService();
        await first.UpdatePreferencesAsync(p => p with { ReminderEnabled = true, ReminderTime = new TimeOnly(hour, minute) });

        var second = CreateService();
        await second.EnsureLoadedAsync();

        Assert.True(second.Current.Preferences.ReminderEnabled);
        Assert.Equal(new TimeOnly(hour, minute), second.Current.Preferences.EffectiveReminderTime);
    }
}
