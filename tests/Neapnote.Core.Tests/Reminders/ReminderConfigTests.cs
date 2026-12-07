using Neapnote.Core.Reminders;
using Neapnote.Core.Settings;

namespace Neapnote.Core.Tests.Reminders;

public class ReminderConfigTests
{
    [Fact]
    public void Valid_stored_values_are_read()
    {
        var config = ReminderConfig.FromStored(ReminderConfig.StoredVersion, true, 7, 45, "de");

        Assert.Equal(new ReminderConfig(true, new TimeOnly(7, 45), "de"), config);
    }

    [Fact]
    public void A_missing_language_follows_the_device()
    {
        Assert.Null(ReminderConfig.FromStored(ReminderConfig.StoredVersion, true, 7, 45, "").Culture);
    }

    [Theory]
    [InlineData(0, 19, 0)]
    [InlineData(99, 19, 0)]
    [InlineData(1, -1, 0)]
    [InlineData(1, 24, 0)]
    [InlineData(1, 19, -1)]
    [InlineData(1, 19, 60)]
    public void Unexpected_stored_values_count_as_off(int version, int hour, int minute)
    {
        Assert.False(ReminderConfig.FromStored(version, true, hour, minute, "de").Enabled);
    }

    [Fact]
    public void A_config_follows_the_preferences()
    {
        var preferences = AppPreferences.Default with
        {
            Culture = "de",
            ReminderEnabled = true,
            ReminderTime = new TimeOnly(0, 0),
        };

        Assert.Equal(new ReminderConfig(true, new TimeOnly(0, 0), "de"), ReminderConfig.From(preferences));
    }

    [Fact]
    public void Without_a_chosen_time_the_config_uses_19_00()
    {
        Assert.Equal(new TimeOnly(19, 0), ReminderConfig.From(AppPreferences.Default).Time);
    }
}
