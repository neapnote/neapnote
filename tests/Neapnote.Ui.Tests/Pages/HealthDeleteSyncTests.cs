using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Ui.Components;
using Neapnote.Ui.Health;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>
/// Both ways of deleting pause the sync like a restore: a running import ends first, none starts
/// while the values go, and none is started afterwards (deleting never started one).
/// </summary>
public class HealthDeleteSyncTests : UiTestContext
{
    private readonly FakeHealthSource _source = new();

    public HealthDeleteSyncTests()
    {
        Services.AddSingleton<IHealthDataSource>(_source);
        EnableHealthConnect();
    }

    private HealthSyncCoordinator Sync => Services.GetRequiredService<HealthSyncCoordinator>();

    private async Task<IRenderedComponent<HealthConnectPage>> RenderAsync()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = m.Module == ModuleId.Movement }).ToList());
        _source.Granted.Add(HealthDataKind.Steps);
        await AddHealthSamplesAsync(FakeHealthSource.Steps(FakeHealthSource.Watch, new DateOnly(2026, 10, 27)));
        return Render<HealthConnectPage>();
    }

    /// <summary>A sync that keeps reading until it is stopped.</summary>
    private async Task<Task<HealthSyncReport?>> StartBlockedSyncAsync()
    {
        _source.ReadGate = new TaskCompletionSource();
        var run = Sync.RunAsync();
        while (_source.Reads == 0)
        {
            await Task.Yield();
        }

        return run;
    }

    private static Task ClickAsync(IRenderedComponent<HealthConnectPage> cut, string text) =>
        cut.InvokeAsync(() => cut.FindAll("button").Single(b => b.TextContent.Trim() == text).Click());

    private static async Task DeleteAsync(IRenderedComponent<HealthConnectPage> cut)
    {
        await ClickAsync(cut, "Delete read values …");
        await ClickAsync(cut, "Delete values");
    }

    private static async Task SwitchOffAndDeleteAsync(IRenderedComponent<HealthConnectPage> cut)
    {
        await cut.InvokeAsync(() => cut.Find(".health-switch input[role=switch]").Change(false));
        var sheet = cut.FindComponent<HealthOffSheet>();
        await cut.InvokeAsync(() => sheet.FindAll("button")
            .Single(b => b.TextContent.Trim() == "Switch off and delete values").Click());
    }

    public static TheoryData<bool> Ways => [false, true];

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task A_running_sync_ends_before_deleting_and_none_starts_while_or_after(bool switchOff)
    {
        var cut = await RenderAsync();
        var run = await StartBlockedSyncAsync();
        bool? runningWhileDeleting = null;
        HealthSyncReport? startedWhileDeleting = null;
        HealthSamples.OnDeleteAll = async () =>
        {
            runningWhileDeleting = Sync.IsRunning || !run.IsCompleted;
            startedWhileDeleting = await Sync.RunAsync();
        };
        var started = 0;
        Sync.Started += () => Interlocked.Increment(ref started);

        await (switchOff ? SwitchOffAndDeleteAsync(cut) : DeleteAsync(cut));
        await Task.Delay(50);

        Assert.False(runningWhileDeleting);
        Assert.Null(startedWhileDeleting);
        Assert.Empty(HealthSamples.Samples);
        Assert.Equal(0, started);
        Assert.False(Sync.IsRunning);
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task The_sync_is_released_after_a_failed_delete(bool switchOff)
    {
        _source.RevokeAtOnce = false;
        var cut = await RenderAsync();
        HealthSamples.OnDeleteAll = () => throw new IOException();

        await (switchOff ? SwitchOffAndDeleteAsync(cut) : DeleteAsync(cut));
        // Switched on again, the next run must not be blocked by a suspension that was never released.
        await EnableHealthConnectAsync();

        Assert.NotNull(await Sync.RunAsync());
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task The_screen_stays_on_while_deleting_and_is_released_afterwards(bool switchOff)
    {
        var cut = await RenderAsync();
        var activeWhileDeleting = -1;
        HealthSamples.OnDeleteAll = () =>
        {
            activeWhileDeleting = ScreenAwake.Active;
            return Task.CompletedTask;
        };

        await (switchOff ? SwitchOffAndDeleteAsync(cut) : DeleteAsync(cut));

        Assert.Equal(1, activeWhileDeleting);
        Assert.Equal(0, ScreenAwake.Active);
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task The_screen_is_released_after_a_failed_delete(bool switchOff)
    {
        _source.RevokeAtOnce = false;
        var cut = await RenderAsync();
        HealthSamples.OnDeleteAll = () => throw new IOException();

        await (switchOff ? SwitchOffAndDeleteAsync(cut) : DeleteAsync(cut));

        Assert.Equal(1, ScreenAwake.Requests);
        Assert.Equal(0, ScreenAwake.Active);
    }
}
