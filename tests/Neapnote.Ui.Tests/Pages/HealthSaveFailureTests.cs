using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Ui.Components;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>A setting that cannot be saved leaves the read values and the access as they were.</summary>
public class HealthSaveFailureTests : UiTestContext
{
    private readonly FakeHealthSource _source = new();

    private async Task<IRenderedComponent<HealthConnectPage>> RenderWithValuesAsync()
    {
        Services.AddSingleton<IHealthDataSource>(_source);
        EnableHealthConnect();
        _source.Granted.Add(HealthDataKind.Steps);
        await AddHealthSamplesAsync(FakeHealthSource.Steps(FakeHealthSource.Watch, new DateOnly(2026, 10, 27)));
        await Settings.EnsureLoadedAsync();
        return Render<HealthConnectPage>();
    }

    private static AngleSharp.Dom.IElement MainSwitch(IRenderedComponent<HealthConnectPage> cut) =>
        cut.Find(".health-switch input[role=switch]");

    [Fact]
    public async Task Keeping_when_off_cannot_be_saved_changes_nothing_and_shows_on_again()
    {
        var cut = await RenderWithValuesAsync();
        await cut.InvokeAsync(() => MainSwitch(cut).Change(false));
        Repository.FailWritesWith = new IOException();

        await cut.InvokeAsync(() => cut.FindComponent<HealthOffSheet>().Find("button.button--primary").Click());

        Repository.FailWritesWith = null;
        Assert.True(await Services.GetRequiredService<HealthSettingsStore>().IsEnabledAsync());
        Assert.Equal(0, _source.Revoked);
        Assert.NotEmpty(HealthSamples.Samples);
        Assert.Empty(cut.FindComponents<HealthOffSheet>());
        Assert.NotNull(MainSwitch(cut).GetAttribute("checked"));
    }

    [Fact]
    public async Task Deleting_when_off_cannot_be_saved_keeps_the_values_and_the_sheet_says_so()
    {
        var cut = await RenderWithValuesAsync();
        await cut.InvokeAsync(() => MainSwitch(cut).Change(false));
        Repository.FailWritesWith = new IOException();

        await cut.InvokeAsync(() => cut.FindComponent<HealthOffSheet>().FindAll("button")[1].Click());

        Repository.FailWritesWith = null;
        Assert.True(await Services.GetRequiredService<HealthSettingsStore>().IsEnabledAsync());
        Assert.Equal(0, _source.Revoked);
        Assert.NotEmpty(HealthSamples.Samples);
        Assert.NotEmpty(HealthDays.Days);
        var sheet = cut.FindComponent<HealthOffSheet>();
        Assert.Contains("could not be saved", sheet.Find("[role=alert]").TextContent, StringComparison.Ordinal);

        // A second try works once saving works again.
        await cut.InvokeAsync(() => sheet.FindAll("button")[1].Click());
        Assert.Empty(HealthSamples.Samples);
        Assert.Equal(1, _source.Revoked);
    }

    [Fact]
    public async Task A_granted_access_is_not_shown_as_refused_when_the_prompt_state_cannot_be_cleared()
    {
        // Partly granted: the page then keeps "Allow" for the rest, where a refusal would be named.
        _source.GrantOnly = new HashSet<HealthDataKind> { HealthDataKind.SleepSession };
        Services.AddSingleton<IHealthDataSource>(_source);
        EnableHealthConnect();
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = m.Module == ModuleId.Sleep }).ToList());
        await Services.GetRequiredService<HealthSettingsStore>().SaveAccessPromptAsync(new HealthAccessPromptState(1, Clock.Today()));
        var cut = Render<HealthConnectPage>();
        Repository.FailWritesWith = new IOException();

        await cut.InvokeAsync(() => cut.FindAll("button").Single(b => b.TextContent.Trim() == "Allow access").Click());

        Assert.Single(_source.Requests);
        cut.WaitForAssertion(() => Assert.Contains("Sync now", cut.Markup));
        Assert.Contains(HealthDataKind.SleepSession, _source.Granted);
        Assert.DoesNotContain("No access was granted", cut.Markup, StringComparison.Ordinal);
    }
}
