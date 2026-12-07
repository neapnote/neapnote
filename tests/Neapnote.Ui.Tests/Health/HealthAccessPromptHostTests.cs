using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Health;
using Neapnote.Core.Platform;
using Neapnote.Ui.Components;
using Neapnote.Ui.Health;

namespace Neapnote.Ui.Tests.Health;

public class HealthAccessPromptHostTests : UiTestContext
{
    private readonly FakeHealthSource _source = new();

    private HealthSettingsStore Store => Services.GetRequiredService<HealthSettingsStore>();

    private async Task OnWithoutAccessAsync(bool syncedBefore = true)
    {
        Services.AddSingleton<IHealthDataSource>(_source);
        EnableHealthConnect();
        await Settings.EnsureLoadedAsync();
        if (syncedBefore)
        {
            await Store.SaveSyncStateAsync(new HealthSyncState(new Dictionary<HealthDataKind, string>(), Clock.UtcNow.AddDays(-1)));
        }
    }

    private static IRenderedComponent<HealthAccessSheet>? Sheet(IRenderedComponent<HealthAccessPromptHost> cut) =>
        cut.FindComponents<HealthAccessSheet>().SingleOrDefault();

    [Fact]
    public async Task On_without_access_it_names_the_state_once_per_start()
    {
        await OnWithoutAccessAsync();

        var cut = Render<HealthAccessPromptHost>();

        var sheet = Sheet(cut)!;
        Assert.Equal("Health Connect without access", sheet.Find("h2").TextContent);
        Assert.Contains("Android has taken the permission back", sheet.Markup);
        Assert.DoesNotContain("last note", sheet.Markup);
        Assert.Equal(["Allow access", "Switch off Health Connect", "Later"], sheet.FindAll("button").Select(b => b.TextContent.Trim()));
        Assert.Contains("button--primary", sheet.FindAll("button")[0].ClassList);
        Assert.Equal(new HealthAccessPromptState(1, Clock.Today()), await Store.LoadAccessPromptAsync());

        Assert.Null(Sheet(Render<HealthAccessPromptHost>()));
    }

    [Fact]
    public async Task Coming_back_after_a_longer_pause_asks_again_on_a_new_day_while_today_is_open()
    {
        await OnWithoutAccessAsync(syncedBefore: false);
        var sync = Services.GetRequiredService<HealthSyncCoordinator>();
        var cut = Render<HealthAccessPromptHost>();
        await cut.InvokeAsync(() => Sheet(cut)!.FindAll("button")[2].Click());

        // A longer pause on the same day: nothing.
        sync.OnPaused();
        Clock.UtcNow += HealthSyncCoordinator.ResumeInterval;
        await sync.OnResumed();
        Assert.Null(Sheet(cut));

        sync.OnPaused();
        Clock.UtcNow += TimeSpan.FromDays(1);
        await sync.OnResumed();

        cut.WaitForAssertion(() => Assert.NotNull(Sheet(cut)));
        Assert.Contains("access is not allowed yet", Sheet(cut)!.Markup);
        Assert.Equal(2, (await Store.LoadAccessPromptAsync()).Count);
    }

    [Fact]
    public async Task A_short_pause_does_not_ask_again_even_when_the_last_run_is_old()
    {
        // Seen on the test device: switched on without allowing starts no run, so the last run is the one of the start.
        await OnWithoutAccessAsync(syncedBefore: false);
        var sync = Services.GetRequiredService<HealthSyncCoordinator>();
        await sync.RunAsync();
        Assert.NotNull(await sync.TakeAccessPromptAsync());
        Clock.UtcNow += TimeSpan.FromDays(1);

        sync.OnPaused();
        Clock.UtcNow += TimeSpan.FromMinutes(10);
        await sync.OnResumed();

        Assert.Null(await sync.TakeAccessPromptAsync());
    }

    [Fact]
    public async Task Coming_back_without_a_pause_does_not_ask_again()
    {
        await OnWithoutAccessAsync(syncedBefore: false);
        var sync = Services.GetRequiredService<HealthSyncCoordinator>();
        Assert.NotNull(await sync.TakeAccessPromptAsync());
        Clock.UtcNow += TimeSpan.FromDays(1);

        await sync.OnResumed();

        Assert.Null(await sync.TakeAccessPromptAsync());
    }

    [Fact]
    public async Task Never_allowed_says_that_access_is_not_allowed_yet()
    {
        await OnWithoutAccessAsync(syncedBefore: false);

        var sheet = Sheet(Render<HealthAccessPromptHost>())!;

        Assert.Contains("access is not allowed yet", sheet.Markup);
    }

    [Fact]
    public async Task The_third_time_says_it_is_the_last_and_after_that_it_stays_quiet()
    {
        await OnWithoutAccessAsync();
        await Store.SaveAccessPromptAsync(new HealthAccessPromptState(2, Clock.Today().AddDays(-1)));

        var sheet = Sheet(Render<HealthAccessPromptHost>())!;

        Assert.Contains("This is the last note about it.", sheet.Markup);
        Assert.False(HealthAccessPrompt.IsDue(await Store.LoadAccessPromptAsync(), Clock.Today().AddDays(1)));
    }

    [Fact]
    public async Task Not_twice_on_one_day()
    {
        await OnWithoutAccessAsync();
        await Store.SaveAccessPromptAsync(new HealthAccessPromptState(1, Clock.Today()));

        Assert.Null(Sheet(Render<HealthAccessPromptHost>()));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task A_clear_state_shows_nothing_and_starts_the_count_again(bool enabled, bool granted)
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
        await Store.SaveAccessPromptAsync(new HealthAccessPromptState(2, Clock.Today().AddDays(-1)));

        Assert.Null(Sheet(Render<HealthAccessPromptHost>()));
        Assert.Equal(HealthAccessPromptState.Empty, await Store.LoadAccessPromptAsync());
    }

    [Fact]
    public async Task Not_next_to_the_restore_note()
    {
        await OnWithoutAccessAsync();

        var cut = Render<HealthAccessPromptHost>(p => p.Add(h => h.Suppressed, true));

        Assert.Null(Sheet(cut));
        Assert.Equal(HealthAccessPromptState.Empty, await Store.LoadAccessPromptAsync());
    }

    [Fact]
    public async Task Allowing_asks_android_right_away_and_clears_the_count()
    {
        await OnWithoutAccessAsync();
        var cut = Render<HealthAccessPromptHost>();

        await cut.InvokeAsync(() => Sheet(cut)!.FindAll("button")[0].Click());

        Assert.Single(_source.Requests);
        Assert.NotEmpty(_source.Granted);
        Assert.Null(Sheet(cut));
        Assert.Equal(HealthAccessPromptState.Empty, await Store.LoadAccessPromptAsync());
        Assert.DoesNotContain("settings/health", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_granted_access_stays_granted_when_the_count_cannot_be_cleared()
    {
        await OnWithoutAccessAsync();
        var cut = Render<HealthAccessPromptHost>();
        Repository.FailWritesWith = new IOException();

        await cut.InvokeAsync(() => Sheet(cut)!.FindAll("button")[0].Click());

        Assert.Single(_source.Requests);
        Assert.Null(Sheet(cut));
        Assert.DoesNotContain("settings/health", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task When_android_does_not_ask_any_more_the_health_connect_page_takes_over()
    {
        await OnWithoutAccessAsync();
        _source.Refuse = true;
        var cut = Render<HealthAccessPromptHost>();

        await cut.InvokeAsync(() => Sheet(cut)!.FindAll("button")[0].Click());

        Assert.EndsWith("settings/health", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Switching_off_keeps_the_values_and_ends_the_question()
    {
        await OnWithoutAccessAsync();
        var cut = Render<HealthAccessPromptHost>();

        await cut.InvokeAsync(() => Sheet(cut)!.FindAll("button")[1].Click());

        Assert.False(await Store.IsEnabledAsync());
        Assert.Equal(HealthAccessPromptState.Empty, await Store.LoadAccessPromptAsync());
        Assert.Null(Sheet(cut));
    }
}
