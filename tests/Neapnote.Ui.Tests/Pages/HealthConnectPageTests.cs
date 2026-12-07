using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Ui.Components;
using Neapnote.Ui.Layout;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

public class HealthConnectPageTests : UiTestContext
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private readonly FakeHealthSource _source = new();

    /// <summary>Health Connect is there and the main switch is on.</summary>
    private void UseHealthConnect()
    {
        Services.AddSingleton<IHealthDataSource>(_source);
        EnableHealthConnect();
    }

    private async Task WithModulesAsync(params ModuleId[] enabled) =>
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = enabled.Contains(m.Module) }).ToList());

    private static IElement Button(IRenderedComponent<HealthConnectPage> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text);

    private static IElement MainSwitch(IRenderedComponent<HealthConnectPage> cut) => cut.Find(".health-switch input[role=switch]");

    private static IElement HeartSwitch(IRenderedComponent<HealthConnectPage> cut) =>
        cut.FindAll("input[role=switch]").Single(i => i.ParentElement!.TextContent.Contains("Read heart values", StringComparison.Ordinal));

    [Fact]
    public async Task Off_by_default_only_the_switch_and_the_explanation_are_shown()
    {
        Services.AddSingleton<IHealthDataSource>(_source);
        await Settings.EnsureLoadedAsync();

        var cut = Render<HealthConnectPage>();

        Assert.Null(MainSwitch(cut).GetAttribute("checked"));
        Assert.Contains("Use Health Connect", cut.Markup);
        Assert.Contains("Off by default.", cut.Markup);
        Assert.Single(cut.FindAll("input[role=switch]"));
        Assert.Empty(cut.FindAll("button"));
        AssertLearnMoreLast(cut);
        Assert.Empty(_source.Requests);
    }

    [Fact]
    public async Task Switching_on_leads_into_the_explanation_with_allow_access()
    {
        Services.AddSingleton<IHealthDataSource>(_source);
        await Settings.EnsureLoadedAsync();
        var cut = Render<HealthConnectPage>();

        await cut.InvokeAsync(() => MainSwitch(cut).Change(true));

        Assert.True(await Services.GetRequiredService<HealthSettingsStore>().IsEnabledAsync());
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button"), b => b.TextContent.Trim() == "Allow access"));
        Assert.Equal("One more step", cut.Find(".health-access h2").TextContent);
        Assert.Empty(_source.Requests);
    }

    [Fact]
    public async Task Switching_on_with_access_from_before_syncs_right_away()
    {
        Services.AddSingleton<IHealthDataSource>(_source);
        _source.Granted.Add(HealthDataKind.Steps);
        _source.Samples.Add(FakeHealthSource.Steps(FakeHealthSource.Watch, new DateOnly(2026, 10, 27)));
        await Settings.EnsureLoadedAsync();
        await WithModulesAsync(ModuleId.Movement);
        var cut = Render<HealthConnectPage>();
        Assert.DoesNotContain("Sync now", cut.Markup);

        await cut.InvokeAsync(() => MainSwitch(cut).Change(true));

        cut.WaitForAssertion(() => Assert.Contains("Garmin Connect", cut.Markup), Timeout);
        Assert.Contains("Sync now", cut.Markup);
        Assert.NotEmpty(HealthSamples.Samples);
    }

    [Fact]
    public async Task Switching_off_asks_first_and_cancelling_keeps_it_on()
    {
        UseHealthConnect();
        _source.Granted.Add(HealthDataKind.Steps);
        await Settings.EnsureLoadedAsync();
        var cut = Render<HealthConnectPage>();
        var before = MainSwitch(cut);

        await cut.InvokeAsync(() => MainSwitch(cut).Change(false));

        var sheet = cut.FindComponent<HealthOffSheet>();
        Assert.Contains("Switch off Health Connect?", sheet.Markup);
        Assert.Contains("as soon as you close the app", sheet.Markup);
        var buttons = sheet.FindAll("button");
        Assert.Equal(["Switch off, keep values", "Switch off and delete values", "Cancel"], buttons.Select(b => b.TextContent.Trim()));
        Assert.Contains("button--primary", buttons[0].ClassList);

        await cut.InvokeAsync(() => buttons[2].Click());

        Assert.Empty(cut.FindComponents<HealthOffSheet>());
        Assert.True(await Services.GetRequiredService<HealthSettingsStore>().IsEnabledAsync());
        Assert.Equal(0, _source.Revoked);
        // A new switch element, checked again (the browser had unchecked the old one).
        Assert.NotSame(before, MainSwitch(cut));
        Assert.NotNull(MainSwitch(cut).GetAttribute("checked"));
    }

    [Fact]
    public async Task Switching_off_and_keeping_hides_the_values_and_gives_the_access_back()
    {
        UseHealthConnect();
        _source.Granted.Add(HealthDataKind.Steps);
        await AddHealthSamplesAsync(FakeHealthSource.Steps(FakeHealthSource.Watch, new DateOnly(2026, 10, 27)));
        await Settings.EnsureLoadedAsync();
        var cut = Render<HealthConnectPage>();

        await cut.InvokeAsync(() => MainSwitch(cut).Change(false));
        await cut.InvokeAsync(() => cut.FindComponent<HealthOffSheet>().Find("button.button--primary").Click());

        Assert.False(await Services.GetRequiredService<HealthSettingsStore>().IsEnabledAsync());
        Assert.Equal(1, _source.Revoked);
        Assert.NotEmpty(HealthSamples.Samples);
        Assert.NotEmpty(HealthDays.Days);
        Assert.True((await Services.GetRequiredService<HealthDayService>().GetDayAsync(new DateOnly(2026, 10, 27))).IsEmpty);
        Assert.Empty(cut.FindAll("button"));
        Assert.Null(MainSwitch(cut).GetAttribute("checked"));
    }

    private Task SyncedBeforeAsync() =>
        Services.GetRequiredService<HealthSettingsStore>().SaveSyncStateAsync(
            new HealthSyncState(new Dictionary<HealthDataKind, string>(), Clock.UtcNow.AddDays(-1)));

    [Fact]
    public async Task On_without_access_after_a_sync_says_so_and_offers_access_at_the_top()
    {
        UseHealthConnect();
        await Settings.EnsureLoadedAsync();
        await SyncedBeforeAsync();

        var cut = Render<HealthConnectPage>();

        var notice = cut.Find(".health-switch + .health-access");
        Assert.Equal("No access any more", notice.QuerySelector("h2")!.TextContent);
        Assert.Contains("Android has taken the permission back", notice.TextContent);
        Assert.Single(cut.FindAll("button"), b => b.TextContent.Trim() == "Allow access");
        Assert.NotNull(notice.QuerySelector("button.button--primary"));
        Assert.DoesNotContain("You don't enter anything for this", cut.Markup);

        await cut.InvokeAsync(() => notice.QuerySelector("button")!.Click());

        Assert.Single(_source.Requests);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".health-access")), Timeout);
    }

    [Fact]
    public async Task On_without_access_and_never_synced_names_the_one_more_step_above_the_explanation()
    {
        UseHealthConnect();
        await Settings.EnsureLoadedAsync();

        var cut = Render<HealthConnectPage>();

        var card = cut.Find(".health-switch + .health-access");
        Assert.Equal("One more step", card.QuerySelector("h2")!.TextContent);
        Assert.Contains("otherwise it reads no values", card.TextContent);
        Assert.NotNull(card.QuerySelector("button.button--primary"));
        Assert.Single(cut.FindAll("button"), b => b.TextContent.Trim() == "Allow access");
        Assert.Contains("You don't enter anything for this", cut.Find(".health-access + p").TextContent);
    }

    [Fact]
    public async Task Switched_off_and_on_again_before_closing_says_that_android_still_takes_the_access_back()
    {
        UseHealthConnect();
        _source.RevokeAtOnce = false;
        _source.Granted.Add(HealthDataKind.SleepSession);
        await Settings.EnsureLoadedAsync();
        var cut = Render<HealthConnectPage>();
        Assert.Empty(cut.FindAll(".health-switch__note"));

        await cut.InvokeAsync(() => MainSwitch(cut).Change(false));
        await cut.InvokeAsync(() => cut.FindComponent<HealthOffSheet>().Find("button.button--primary").Click());
        await cut.InvokeAsync(() => MainSwitch(cut).Change(true));

        var note = cut.Find(".health-switch .health-switch__note");
        Assert.Equal("You just switched Health Connect off. Android takes the permission back as soon as you close the app. After that, allow access here once again.",
            note.TextContent);
        Assert.Equal("status", note.GetAttribute("role"));
        Assert.True(Services.GetRequiredService<Neapnote.Ui.Health.HealthSyncCoordinator>().AccessGivenBack);
    }

    [Fact]
    public async Task Switching_off_and_deleting_starts_fresh_without_the_no_access_notice()
    {
        UseHealthConnect();
        _source.Granted.Add(HealthDataKind.Steps);
        await Settings.EnsureLoadedAsync();
        await SyncedBeforeAsync();
        var cut = Render<HealthConnectPage>();

        await cut.InvokeAsync(() => MainSwitch(cut).Change(false));
        await cut.InvokeAsync(() => cut.FindComponent<HealthOffSheet>().FindAll("button")[1].Click());
        await cut.InvokeAsync(() => MainSwitch(cut).Change(true));

        Assert.Equal("One more step", cut.Find(".health-access h2").TextContent);
        Assert.DoesNotContain("No access any more", cut.Markup);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Allowing_or_switching_off_starts_the_count_of_the_start_sheet_again(bool allow)
    {
        UseHealthConnect();
        if (!allow)
        {
            _source.Granted.Add(HealthDataKind.SleepSession);
        }

        await Settings.EnsureLoadedAsync();
        var store = Services.GetRequiredService<HealthSettingsStore>();
        await store.SaveAccessPromptAsync(new HealthAccessPromptState(1, Clock.Today()));
        var cut = Render<HealthConnectPage>();

        if (allow)
        {
            await cut.InvokeAsync(() => Button(cut, "Allow access").Click());
        }
        else
        {
            await cut.InvokeAsync(() => MainSwitch(cut).Change(false));
            await cut.InvokeAsync(() => cut.FindComponent<HealthOffSheet>().Find("button.button--primary").Click());
        }

        Assert.Equal(HealthAccessPromptState.Empty, await store.LoadAccessPromptAsync());
    }

    [Fact]
    public async Task Switching_off_and_deleting_removes_the_read_values()
    {
        UseHealthConnect();
        _source.Granted.Add(HealthDataKind.Steps);
        await AddHealthSamplesAsync(FakeHealthSource.Steps(FakeHealthSource.Watch, new DateOnly(2026, 10, 27)));
        await Settings.EnsureLoadedAsync();
        var cut = Render<HealthConnectPage>();

        await cut.InvokeAsync(() => MainSwitch(cut).Change(false));
        await cut.InvokeAsync(() => cut.FindComponent<HealthOffSheet>().FindAll("button")[1].Click());

        Assert.False(await Services.GetRequiredService<HealthSettingsStore>().IsEnabledAsync());
        Assert.Equal(1, _source.Revoked);
        Assert.Empty(HealthSamples.Samples);
        Assert.Empty(HealthDays.Days);
    }

    [Fact]
    public async Task Without_health_connect_the_page_only_says_so()
    {
        await Settings.EnsureLoadedAsync();

        var cut = Render<HealthConnectPage>();

        Assert.Contains("not available on this device", cut.Markup);
        Assert.Empty(cut.FindAll("button"));
    }

    [Fact]
    public async Task Before_the_first_grant_it_explains_the_kinds_of_the_enabled_modules()
    {
        UseHealthConnect();
        await Settings.EnsureLoadedAsync();
        await WithModulesAsync(ModuleId.Sleep, ModuleId.Movement, ModuleId.Energy);

        var cut = Render<HealthConnectPage>();

        var groups = cut.FindAll("#health-read-heading ~ .list-group .choice-title").Select(e => e.TextContent).ToList();
        Assert.Equal(["Sleep", "Movement", "Read heart values"], groups);
        Assert.DoesNotContain("Nutrition", cut.Markup);
        Assert.Contains("encrypted on this device", cut.Markup);
        Assert.Equal("true", cut.Find("input[role=switch]").GetAttribute("checked") is null ? "false" : "true");
        AssertLearnMoreLast(cut);
    }

    [Fact]
    public async Task Allowing_asks_only_for_the_wanted_kinds_and_shows_the_status()
    {
        UseHealthConnect();
        await Settings.EnsureLoadedAsync();
        await WithModulesAsync(ModuleId.Sleep);
        var cut = Render<HealthConnectPage>();

        await cut.InvokeAsync(() => Button(cut, "Allow access").Click());

        var asked = Assert.Single(_source.Requests);
        Assert.Equal(
            new HashSet<HealthDataKind>
            {
                HealthDataKind.SleepSession, HealthDataKind.HeartRate, HealthDataKind.RestingHeartRate,
                HealthDataKind.HeartRateVariabilityRmssd,
            },
            asked);
        cut.WaitForAssertion(() => Assert.Contains("Sync now", cut.Markup));
        cut.WaitForAssertion(() => Assert.Contains("Without values (4)", cut.Markup), Timeout);
    }

    [Fact]
    public async Task A_refusal_says_so_and_offers_health_connect()
    {
        UseHealthConnect();
        _source.Refuse = true;
        await Settings.EnsureLoadedAsync();
        var cut = Render<HealthConnectPage>();

        await cut.InvokeAsync(() => Button(cut, "Allow access").Click());

        cut.WaitForAssertion(() => Assert.Contains("No access was granted", cut.Markup));
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Trim() == "Allow access");
        await cut.InvokeAsync(() => Button(cut, "Open Health Connect").Click());
        Assert.Equal(1, _source.SettingsOpened);
    }

    [Fact]
    public async Task Without_a_matching_module_and_heart_off_nothing_can_be_asked()
    {
        UseHealthConnect();
        await Settings.EnsureLoadedAsync();
        await WithModulesAsync(ModuleId.Energy);
        await Services.GetRequiredService<HealthSettingsStore>().SaveAsync(HealthSettings.Defaults with { HeartEnabled = false, Enabled = true });

        var cut = Render<HealthConnectPage>();

        Assert.Contains("Turn on sleep, movement", cut.Markup);
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Trim() == "Allow access");
    }

    [Fact]
    public async Task The_heart_switch_is_saved()
    {
        UseHealthConnect();
        await Settings.EnsureLoadedAsync();
        var cut = Render<HealthConnectPage>();

        await cut.InvokeAsync(() => HeartSwitch(cut).Change(false));

        var saved = await Services.GetRequiredService<HealthSettingsStore>().LoadAsync();
        Assert.False(saved.HeartEnabled);
        Assert.True(saved.Enabled);
    }

    [Fact]
    public async Task Connected_values_are_listed_per_app_and_only_a_real_choice_can_be_tapped()
    {
        UseHealthConnect();
        await Settings.EnsureLoadedAsync();
        await WithModulesAsync(ModuleId.Sleep, ModuleId.Movement);
        _source.Granted.UnionWith([HealthDataKind.Steps, HealthDataKind.Distance, HealthDataKind.FloorsClimbed]);
        var day = new DateOnly(2026, 10, 27);
        HealthSample[] steps =
        [
            FakeHealthSource.Steps(FakeHealthSource.Watch, day), FakeHealthSource.Steps(FakeHealthSource.Watch, day.AddDays(-1)),
            FakeHealthSource.Steps(FakeHealthSource.Phone, day), FakeHealthSource.Steps("com.unknown.app", day.AddDays(-2)),
        ];
        var distance = FakeHealthSource.Steps(FakeHealthSource.Watch, day) with { Kind = HealthDataKind.Distance, Id = "d1" };
        await HealthSamples.ApplyAsync(HealthDataKind.Steps, steps, [], null);
        await HealthSamples.ApplyAsync(HealthDataKind.Distance, [distance], [], null);
        // Health Connect has the same values: the sync after the source change imports the window again and must
        // not take them away (with an empty source the day vanished, and the test depended on timing).
        _source.Samples.AddRange([.. steps, distance]);

        var cut = Render<HealthConnectPage>();

        // Per app, plain text: names instead of package names, and an unknown app gets a neutral name.
        var apps = cut.FindAll("div.list-row").Select(r => r.TextContent.Trim()).ToList();
        Assert.Contains(apps, a => a.StartsWith("Garmin Connect", StringComparison.Ordinal) && a.Contains("Steps, Distance"));
        Assert.Contains(apps, a => a.StartsWith("Phone Steps", StringComparison.Ordinal));
        Assert.Contains(apps, a => a.StartsWith("Another app", StringComparison.Ordinal));
        Assert.DoesNotContain("com.garmin", cut.Markup);
        // Only steps has several sources, so only steps can be tapped.
        var choice = Assert.Single(cut.FindAll("button.list-row--button"));
        Assert.Contains("Source for Steps", choice.TextContent);
        Assert.Contains("Automatic · Garmin Connect", choice.TextContent);
        Assert.Contains("No access: Sleep, Workouts", cut.Markup);
        // Kinds without values stay folded; unfolded they name the kinds. The explanation never hides in the fold.
        var more = cut.Find(".health-empty button");
        Assert.Equal("Without values (1)", more.TextContent.Trim());
        Assert.Equal("false", more.GetAttribute("aria-expanded"));
        Assert.DoesNotContain("Floors climbed", cut.Markup);
        await cut.InvokeAsync(() => more.Click());
        Assert.Equal("true", cut.Find(".health-empty button").GetAttribute("aria-expanded"));
        Assert.Contains("Floors climbed", cut.Find(".health-empty__body").TextContent);
        Assert.Contains("Health Connect has no values for these so far. They appear here as soon as a device or an app puts them there.", cut.Markup);
        Assert.Empty(cut.FindAll(".health-empty__body a"));
        AssertLearnMoreLast(cut);
        Assert.Contains("Allow access for new values", cut.Markup);

        await cut.InvokeAsync(() => cut.Find("button.list-row--button").Click());
        var sheet = cut.FindComponent<HealthSourceSheet>();
        Assert.Equal(["Automatic", "Garmin Connect", "Phone Steps", "Another app"], sheet.FindAll(".choice-title").Select(e => e.TextContent));
        // The sheet says what a change means before it is made.
        Assert.Contains("all days are calculated again", sheet.Markup);
        await cut.InvokeAsync(() => sheet.FindAll("button[role=radio]")[2].Click());

        var saved = await Services.GetRequiredService<HealthSettingsStore>().LoadAsync();
        Assert.Equal(FakeHealthSource.Phone, saved.PreferredOrigins[HealthDataKind.Steps]);
        cut.WaitForAssertion(() => Assert.Contains("Phone Steps", cut.Find("button.list-row--button").TextContent), Timeout);
        // The day values follow the new source; that runs in the background, slower while other test classes run.
        cut.WaitForAssertion(() => Assert.Equal(FakeHealthSource.Phone, HealthDays.Days[day].Steps?.Origin), Timeout);
    }

    [Fact]
    public async Task Deleting_needs_a_confirmation_where_cancel_comes_first_and_resets_the_sync()
    {
        UseHealthConnect();
        await Settings.EnsureLoadedAsync();
        await WithModulesAsync(ModuleId.Movement);
        _source.Granted.Add(HealthDataKind.Steps);
        await AddHealthSamplesAsync(FakeHealthSource.Steps(FakeHealthSource.Watch, new DateOnly(2026, 10, 27)));
        Assert.NotEmpty(HealthDays.Days);
        var store = Services.GetRequiredService<HealthSettingsStore>();
        await store.SaveSyncStateAsync(new HealthSyncState(
            new Dictionary<HealthDataKind, string> { [HealthDataKind.Steps] = "t" }, Clock.UtcNow));
        var cut = Render<HealthConnectPage>();

        await cut.InvokeAsync(() => Button(cut, "Delete read values …").Click());
        var confirm = cut.Find(".health-delete");
        Assert.Equal(["Cancel", "Delete values"], confirm.QuerySelectorAll("button").Select(b => b.TextContent.Trim()));
        Assert.Contains("button--primary", confirm.QuerySelectorAll("button")[0].ClassName);
        await cut.InvokeAsync(() => Button(cut, "Delete values").Click());

        Assert.Empty(HealthSamples.Samples);
        Assert.Empty(HealthDays.Days);
        Assert.Empty((await store.LoadSyncStateAsync()).Tokens);
        cut.WaitForAssertion(() => Assert.Contains("Read values deleted.", cut.Markup));
    }

    [Fact]
    public async Task After_deleting_one_line_under_the_button_says_that_the_app_works_until_the_sync_is_done()
    {
        UseHealthConnect();
        await Settings.EnsureLoadedAsync();
        await WithModulesAsync(ModuleId.Movement);
        _source.Granted.Add(HealthDataKind.Steps);
        await AddHealthSamplesAsync(FakeHealthSource.Steps(FakeHealthSource.Watch, new DateOnly(2026, 10, 27)));
        _source.Samples.Add(FakeHealthSource.Steps(FakeHealthSource.Watch, new DateOnly(2026, 10, 27)));
        var cut = Render<HealthConnectPage>();
        await cut.InvokeAsync(() => Button(cut, "Delete read values …").Click());
        await cut.InvokeAsync(() => Button(cut, "Delete values").Click());

        _source.ReadGate = new TaskCompletionSource();
        var sync = cut.InvokeAsync(() => Button(cut, "Sync now").Click());

        // Under the button, also without the values section, and the button stays busy.
        cut.WaitForAssertion(() => Assert.Contains("Reading values from Health Connect",
            cut.Find(".health-actions + .health-sync-status").TextContent.Trim()), Timeout);
        Assert.Equal("true", Button(cut, "Syncing …").GetAttribute("aria-busy"));
        _source.ReadGate.SetResult();
        await sync;
        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".health-sync-status__line"));
            Assert.Contains("Garmin Connect", cut.Markup);
        }, Timeout);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_a_long_sync_adds_that_it_can_take_a_while(bool long_)
    {
        UseHealthConnect();
        await Settings.EnsureLoadedAsync();
        await WithModulesAsync(ModuleId.Movement);
        _source.Granted.Add(HealthDataKind.Steps);
        _source.ReadGate = new TaskCompletionSource();
        var cut = Render<HealthSyncStatus>(p => p
            .Add(s => s.HintDelay, TimeSpan.Zero)
            .Add(s => s.LongHintDelay, long_ ? TimeSpan.Zero : TimeSpan.FromHours(1)));

        var sync = Services.GetRequiredService<Neapnote.Ui.Health.HealthSyncCoordinator>().RunAsync();

        cut.WaitForAssertion(() => Assert.Contains("Reading values from Health Connect", cut.Markup), Timeout);
        if (long_)
        {
            cut.WaitForAssertion(() => Assert.Contains("This can take a while.", cut.Markup), Timeout);
        }
        else
        {
            Assert.DoesNotContain("This can take a while.", cut.Markup);
        }

        _source.ReadGate.SetResult();
        await sync;
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".health-sync-status__line")), Timeout);
    }

    [Fact]
    public async Task A_short_sync_shows_no_status_line()
    {
        UseHealthConnect();
        await Settings.EnsureLoadedAsync();
        await WithModulesAsync(ModuleId.Movement);
        _source.Granted.Add(HealthDataKind.Steps);
        var cut = Render<HealthSyncStatus>(p => p.Add(s => s.HintDelay, TimeSpan.FromMilliseconds(200)));

        await Services.GetRequiredService<Neapnote.Ui.Health.HealthSyncCoordinator>().RunAsync();
        await Task.Delay(400);

        Assert.Empty(cut.FindAll(".health-sync-status__line"));
        Assert.Equal("status", cut.Find("p").GetAttribute("role"));
    }

    [Fact]
    public async Task The_last_sync_is_named_relative_to_today()
    {
        UseHealthConnect();
        await Settings.EnsureLoadedAsync();
        _source.Granted.Add(HealthDataKind.Steps);
        await Services.GetRequiredService<HealthSettingsStore>().SaveSyncStateAsync(
            new HealthSyncState(new Dictionary<HealthDataKind, string>(), Clock.UtcNow.AddHours(-1)));

        var cut = Render<HealthConnectPage>();

        Assert.Contains("Last synced today, 8:00", cut.Markup);
    }

    [Fact]
    public async Task The_hub_shows_the_row_only_with_health_connect()
    {
        await Settings.EnsureLoadedAsync();
        Assert.DoesNotContain("settings/health", Render<SettingsPage>().Markup);
    }

    [Theory]
    [InlineData(false, false, "Off")]
    [InlineData(false, true, "Off")]
    [InlineData(true, false, "Not connected")]
    [InlineData(true, true, "Connected")]
    public async Task The_hub_row_tells_whether_it_is_off_or_connected(bool enabled, bool granted, string note)
    {
        await HubNoteAsync(enabled, granted, syncedBefore: false, note);
    }

    [Fact]
    public async Task The_hub_row_says_no_access_when_the_access_is_gone_after_a_sync()
    {
        await HubNoteAsync(enabled: true, granted: false, syncedBefore: true, "No access");
    }

    private async Task HubNoteAsync(bool enabled, bool granted, bool syncedBefore, string note)
    {
        Services.AddSingleton<IHealthDataSource>(_source);
        if (enabled)
        {
            EnableHealthConnect();
        }

        if (granted)
        {
            _source.Granted.Add(HealthDataKind.SleepSession);
        }

        await Settings.EnsureLoadedAsync();
        if (syncedBefore)
        {
            await SyncedBeforeAsync();
        }

        var row = Render<SettingsPage>().Find("a[href='settings/health'] .choice-note");

        Assert.Equal(note, row.TextContent);
    }

    [Fact]
    public async Task The_explanation_shows_the_way_of_the_values_and_leads_back()
    {
        await Settings.EnsureLoadedAsync();

        var cut = Render<HealthAboutPage>();

        Assert.Equal("How Health Connect works", cut.Find("h1").TextContent);
        Assert.Equal("Health Connect is part of Android. It keeps health values on your phone and decides which app may read them.",
            cut.Find("h1 + p").TextContent);
        Assert.Equal("How the values travel", cut.Find("ol.health-flow").GetAttribute("aria-label"));
        Assert.Equal(["A device measures", "The device's app", "Health Connect Part of Android", "neapnote"],
            cut.FindAll(".health-flow__title").Select(e => e.TextContent.Trim()));
        Assert.Equal("On your phone", cut.Find(".health-flow__phone").TextContent);
        Assert.Equal(["What it needs", "What neapnote does with it", "Why values can be missing", "Switching off"],
            cut.FindAll("h2").Select(e => e.TextContent));
        Assert.Equal("settings/health", cut.Find("a.button--quiet").GetAttribute("href"));
    }

    [Fact]
    public async Task A_host_request_navigates_once()
    {
        await Settings.EnsureLoadedAsync();
        var requests = Services.GetRequiredService<HostNavigation>();
        var navigation = Services.GetRequiredService<NavigationManager>();
        requests.Request("settings/health/privacy");

        Render<HostNavigationHost>();

        Assert.EndsWith("/settings/health/privacy", navigation.Uri, StringComparison.Ordinal);
        Assert.Null(requests.Take());
    }

    /// <summary>"Learn more" is the last group of the page in every state, with both background pages, never folded.</summary>
    private static void AssertLearnMoreLast(IRenderedComponent<HealthConnectPage> cut)
    {
        var group = Assert.Single(cut.FindAll(".health-learn-more"));
        Assert.Equal("Learn more", group.QuerySelector("h2")!.TextContent);
        Assert.Equal(
            ["settings/health/about", "settings/health/privacy"],
            group.QuerySelectorAll("a.list-row").Select(a => a.GetAttribute("href")));
        Assert.Same(group, cut.Find("main").Children.Last(e => e.TagName != "DIALOG"));
        Assert.Null(group.Closest(".health-empty"));
    }
}
