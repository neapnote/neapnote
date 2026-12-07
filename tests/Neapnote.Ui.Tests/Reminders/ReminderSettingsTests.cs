using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Platform;
using Neapnote.Ui.Components;

namespace Neapnote.Ui.Tests.Reminders;

public class ReminderSettingsTests : UiTestContext
{
    private readonly FakeNotifications _notifications = new();

    public ReminderSettingsTests() => Services.AddSingleton<INotificationService>(_notifications);

    private async Task<IRenderedComponent<ReminderSettings>> RenderLoadedAsync()
    {
        await Settings.EnsureLoadedAsync();
        return Render<ReminderSettings>();
    }

    private static void TurnOn(IRenderedComponent<ReminderSettings> cut) =>
        cut.Find("input[role=switch]").Change(true);

    [Fact]
    public async Task Off_by_default_without_asking_for_anything()
    {
        var cut = await RenderLoadedAsync();

        Assert.False(cut.Find("input[role=switch]").HasAttribute("checked"));
        Assert.Empty(cut.FindAll("dialog"));
        Assert.Equal(0, _notifications.Requests);
        Assert.Empty(cut.FindAll(".reminder-blocked"));
    }

    [Fact]
    public async Task Without_notifications_the_section_is_missing()
    {
        _notifications.IsAvailable = false;

        var cut = await RenderLoadedAsync();

        Assert.Empty(cut.FindAll("section"));
    }

    [Fact]
    public async Task The_explanation_comes_before_the_system_dialog()
    {
        var cut = await RenderLoadedAsync();

        TurnOn(cut);

        Assert.NotEmpty(cut.FindAll("dialog"));
        Assert.Equal(0, _notifications.Requests);
        Assert.False(Settings.Current.Preferences.ReminderEnabled);
    }

    [Fact]
    public async Task Closing_the_explanation_leaves_it_off_without_a_request()
    {
        var cut = await RenderLoadedAsync();
        TurnOn(cut);

        cut.Find("dialog .button--text").Click();

        Assert.Empty(cut.FindAll("dialog"));
        Assert.Equal(0, _notifications.Requests);
        Assert.False(Settings.Current.Preferences.ReminderEnabled);
        Assert.Empty(cut.FindAll(".reminder-blocked"));
    }

    [Fact]
    public async Task Granting_turns_it_on_at_19_00()
    {
        _notifications.GrantOnRequest = true;
        var cut = await RenderLoadedAsync();
        TurnOn(cut);

        cut.Find("dialog .button--primary").Click();

        Assert.Equal(1, _notifications.Requests);
        Assert.True(Settings.Current.Preferences.ReminderEnabled);
        Assert.Equal(new TimeOnly(19, 0), Settings.Current.Preferences.ReminderTime);
        Assert.Equal("19:00", cut.Find("input[type=time]").GetAttribute("value"));
    }

    [Fact]
    public async Task Denying_leaves_it_off_shows_the_way_to_the_system_and_does_not_ask_again()
    {
        var cut = await RenderLoadedAsync();
        TurnOn(cut);

        cut.Find("dialog .button--primary").Click();

        Assert.False(Settings.Current.Preferences.ReminderEnabled);
        Assert.Equal(1, _notifications.Requests);
        Assert.False(cut.Find("input[role=switch]").HasAttribute("checked"));

        cut.Find(".reminder-blocked button").Click();
        Assert.Equal(1, _notifications.SettingsOpened);
        Assert.Equal(1, _notifications.Requests);
    }

    [Fact]
    public async Task With_the_permission_present_there_is_no_explanation()
    {
        _notifications.Granted = true;
        var cut = await RenderLoadedAsync();

        TurnOn(cut);

        Assert.Empty(cut.FindAll("dialog"));
        Assert.Equal(0, _notifications.Requests);
        Assert.True(Settings.Current.Preferences.ReminderEnabled);
    }

    [Fact]
    public async Task A_permission_withdrawn_later_shows_a_notice_and_keeps_the_setting()
    {
        _notifications.Granted = true;
        var cut = await RenderLoadedAsync();
        TurnOn(cut);

        _notifications.Granted = false;
        _notifications.RaisePermissionChanged();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".reminder-blocked")));
        Assert.True(Settings.Current.Preferences.ReminderEnabled);
        Assert.Equal(0, _notifications.Requests);

        _notifications.Granted = true;
        _notifications.RaisePermissionChanged();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".reminder-blocked")));
    }

    [Fact]
    public async Task Changing_the_time_is_stored_and_an_emptied_input_keeps_it()
    {
        _notifications.Granted = true;
        var cut = await RenderLoadedAsync();
        TurnOn(cut);

        cut.Find("input[type=time]").Change("07:30");
        Assert.Equal(new TimeOnly(7, 30), Settings.Current.Preferences.ReminderTime);

        cut.Find("input[type=time]").Change("");
        Assert.Equal(new TimeOnly(7, 30), Settings.Current.Preferences.ReminderTime);
    }

    [Fact]
    public async Task Turning_it_off_keeps_the_chosen_time()
    {
        _notifications.Granted = true;
        var cut = await RenderLoadedAsync();
        TurnOn(cut);
        cut.Find("input[type=time]").Change("07:30");

        cut.Find("input[role=switch]").Change(false);

        Assert.False(Settings.Current.Preferences.ReminderEnabled);
        Assert.Equal(new TimeOnly(7, 30), Settings.Current.Preferences.ReminderTime);
        Assert.Empty(cut.FindAll("input[type=time]"));
    }
}
