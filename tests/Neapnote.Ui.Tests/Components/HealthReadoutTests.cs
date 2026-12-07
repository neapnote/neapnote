using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;
using Neapnote.Ui.Health;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Components;

/// <summary>The Health Connect lines of the cards on "Today".</summary>
public class HealthReadoutTests : UiTestContext
{
    private static readonly DateOnly Today = new(2026, 10, 28);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private readonly FakeHealthSource _source = new();

    public HealthReadoutTests() => Services.AddSingleton<IHealthDataSource>(_source);

    private async Task<IRenderedComponent<Home>> RenderTodayAsync(ModuleId module, DetailLevel level)
    {
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = m.Module == module, DetailLevel = level })
            .ToList());
        var cut = Render<Home>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section.card")), Timeout);
        return cut;
    }

    /// <summary>A night of 7 h 12 min asleep: 80 min deep, 95 min REM, 257 min light, 27 min awake.</summary>
    private Task AddNightAsync()
    {
        var start = new DateTimeOffset(2026, 10, 27, 22, 0, 0, TimeSpan.Zero);
        SleepStage Stage(int from, int to, SleepStageKind kind) => new(start.AddMinutes(from), start.AddMinutes(to), kind);
        return AddHealthSamplesAsync(new HealthSample("night", HealthDataKind.SleepSession, FakeHealthSource.Watch, Today,
            start, start.AddMinutes(459), new HealthPayload
            {
                Stages =
                [
                    Stage(0, 257, SleepStageKind.Light),
                    Stage(257, 337, SleepStageKind.Deep),
                    Stage(337, 364, SleepStageKind.Awake),
                    Stage(364, 459, SleepStageKind.Rem),
                ],
            }));
    }

    private Task AddValueAsync(HealthDataKind kind, double value) =>
        AddHealthSamplesAsync(new HealthSample($"{kind}-1", kind, FakeHealthSource.Watch, Today,
            new DateTimeOffset(2026, 10, 28, 8, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 10, 28, 9, 0, 0, TimeSpan.Zero), new HealthPayload { Value = value }));

    [Fact]
    public async Task The_sleep_card_shows_the_night_with_its_source_and_stages()
    {
        await EnableHealthConnectAsync();
        await AddNightAsync();

        var cut = await RenderTodayAsync(ModuleId.Sleep, DetailLevel.Standard);

        cut.WaitForAssertion(() =>
        {
            var readout = cut.Find(".health-readout");
            Assert.Equal("From Garmin Connect", readout.QuerySelector(".health-readout__source")!.TextContent);
            Assert.Equal("7 h 12 min", readout.QuerySelector(".health-readout__value")!.TextContent);
            Assert.Equal("Deep 1 h 20 min · REM 1 h 35 min · Light 4 h 17 min · Awake 27 min",
                readout.QuerySelector(".health-readout__detail")!.TextContent);
        }, Timeout);
    }

    [Fact]
    public async Task Minimal_shows_only_the_first_line()
    {
        await EnableHealthConnectAsync();
        await AddNightAsync();

        var cut = await RenderTodayAsync(ModuleId.Sleep, DetailLevel.Minimal);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".health-readout__value")), Timeout);
        Assert.Empty(cut.FindAll(".health-readout__detail"));
        Assert.Empty(cut.FindAll(".health-readout__take"));
    }

    [Fact]
    public async Task Taking_over_sets_the_sleep_duration_once_and_the_offer_goes_away()
    {
        await EnableHealthConnectAsync();
        await AddNightAsync();
        var cut = await RenderTodayAsync(ModuleId.Sleep, DetailLevel.Standard);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".health-readout__take")), Timeout);

        cut.Find(".health-readout__take").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("7 h 12 min", cut.Find("output").TextContent);
            Assert.Empty(cut.FindAll(".health-readout__take"));
        }, Timeout);
    }

    [Fact]
    public async Task Without_values_the_card_has_no_line()
    {
        var cut = await RenderTodayAsync(ModuleId.Sleep, DetailLevel.Standard);

        Assert.Empty(cut.FindAll(".health-readout"));
    }

    [Fact]
    public async Task The_movement_card_shows_steps()
    {
        await EnableHealthConnectAsync();
        await AddValueAsync(HealthDataKind.Steps, 3619);

        var cut = await RenderTodayAsync(ModuleId.Movement, DetailLevel.Minimal);

        cut.WaitForAssertion(
            () => Assert.Equal("3,619 steps", cut.Find(".health-readout__value").TextContent), Timeout);
    }

    [Fact]
    public async Task Switched_off_kept_values_are_not_shown()
    {
        await AddValueAsync(HealthDataKind.Steps, 3619);

        var cut = await RenderTodayAsync(ModuleId.Movement, DetailLevel.Minimal);

        Assert.Empty(cut.FindAll(".health-readout"));
    }

    [Fact]
    public async Task The_fluid_card_offers_the_amount_from_standard_on()
    {
        await EnableHealthConnectAsync();
        await AddValueAsync(HealthDataKind.Hydration, 1.6);

        var cut = await RenderTodayAsync(ModuleId.Hydration, DetailLevel.Standard);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("1.6 l", cut.Find(".health-readout__value").TextContent);
            Assert.Equal("Use as amount drunk", cut.Find(".health-readout__take").TextContent);
        }, Timeout);
    }

    [Fact]
    public async Task A_long_sync_says_that_values_are_being_read_until_it_is_done()
    {
        await EnableHealthConnectAsync();
        _source.Granted.Add(HealthDataKind.Steps);
        _source.Samples.Add(FakeHealthSource.Steps(FakeHealthSource.Watch, Today, 2000));
        _source.ReadGate = new TaskCompletionSource();
        var cut = await RenderTodayAsync(ModuleId.Movement, DetailLevel.Minimal);

        var sync = Services.GetRequiredService<HealthSyncCoordinator>().RunAsync();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".health-readout--reading")), Timeout);
        _source.ReadGate.SetResult();
        await sync;
        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".health-readout--reading"));
            Assert.Equal("2,000 steps", cut.Find(".health-readout__value").TextContent);
        }, Timeout);
    }
}
