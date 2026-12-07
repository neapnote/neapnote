using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Ui.Components;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>
/// While the read values are deleted, a wait line stands where the buttons were (their height stays), nothing can be
/// chosen twice, and the page is marked busy so that back does nothing; the sheet cannot be closed either.
/// </summary>
public class HealthDeleteWaitTests : UiTestContext
{
    private const string Deleting = "Deleting the values.";

    private readonly FakeHealthSource _source = new();
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _deletes;

    public HealthDeleteWaitTests()
    {
        Services.AddSingleton<IHealthDataSource>(_source);
        EnableHealthConnect();
        HealthSamples.OnDeleteAll = async () =>
        {
            _deletes++;
            await _release.Task;
        };
    }

    private async Task<IRenderedComponent<HealthConnectPage>> RenderAsync()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = m.Module == ModuleId.Movement }).ToList());
        _source.Granted.Add(HealthDataKind.Steps);
        _source.RevokeAtOnce = false;
        await AddHealthSamplesAsync(FakeHealthSource.Steps(FakeHealthSource.Watch, new DateOnly(2026, 10, 27)));
        return Render<HealthConnectPage>();
    }

    private static Task ClickAsync(IRenderedComponent<HealthConnectPage> cut, string text) =>
        cut.InvokeAsync(() => cut.FindAll("button").Single(b => b.TextContent.Trim() == text).Click());

    [Fact]
    public async Task Deleting_shows_the_wait_line_in_place_of_the_buttons_and_marks_the_page_busy()
    {
        var cut = await RenderAsync();
        await ClickAsync(cut, "Delete read values …");

        var deleting = ClickAsync(cut, "Delete values");

        cut.WaitForAssertion(() =>
            Assert.Equal(Deleting, cut.Find(".health-delete .busy-actions__wait").TextContent.Trim()));
        var actions = cut.Find(".health-delete .busy-actions");
        Assert.True(actions.HasAttribute("data-busy"));
        // The buttons keep their room, but cannot be reached.
        Assert.True(cut.Find(".health-delete .busy-actions__buttons").HasAttribute("inert"));
        Assert.Equal(2, cut.FindAll(".health-delete .busy-actions__buttons button").Count);

        _release.SetResult();
        await deleting;
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-busy]")));
        Assert.Contains("Read values deleted.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_second_tap_does_not_delete_again()
    {
        var cut = await RenderAsync();
        await ClickAsync(cut, "Delete read values …");

        var first = ClickAsync(cut, "Delete values");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-busy]")));
        var second = ClickAsync(cut, "Delete values");
        _release.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(1, _deletes);
    }

    [Fact]
    public async Task Switching_off_and_deleting_keeps_the_sheet_open_with_the_wait_line_until_done()
    {
        var cut = await RenderAsync();
        await cut.InvokeAsync(() => cut.Find(".health-switch input[role=switch]").Change(false));
        var sheet = cut.FindComponent<HealthOffSheet>();

        var deleting = cut.InvokeAsync(() => sheet.FindAll("button")
            .Single(b => b.TextContent.Trim() == "Switch off and delete values").Click());

        cut.WaitForAssertion(() =>
            Assert.Equal(Deleting, sheet.Find(".busy-actions__wait").TextContent.Trim()));
        Assert.True(sheet.Find(".busy-actions").HasAttribute("data-busy"));
        Assert.True(sheet.Find(".busy-actions__buttons").HasAttribute("inert"));

        // Tapping outside does not close the sheet while deleting; neither does a second choice delete again.
        await cut.InvokeAsync(() => sheet.Find("dialog").Click());
        await cut.InvokeAsync(() => sheet.FindAll("button")
            .Single(b => b.TextContent.Trim() == "Switch off and delete values").Click());
        Assert.Single(cut.FindComponents<HealthOffSheet>());

        _release.SetResult();
        await deleting;
        cut.WaitForAssertion(() => Assert.Empty(cut.FindComponents<HealthOffSheet>()));
        Assert.Equal(1, _deletes);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void Tapping_outside_closes_the_sheet_only_while_not_busy(bool busy, int expectedClosed)
    {
        var closed = 0;
        var sheet = Render<HealthOffSheet>(p => p.Add(s => s.Busy, busy).Add(s => s.OnClosed, () => closed++));

        // Escape raises "cancel", which dialog.js prevents while busy; checked in the DevHost.
        sheet.Find("dialog").Click();

        Assert.Equal(expectedClosed, closed);
        // An event Razor does not know (e.g. @oncancel) would be written as a literal attribute and break the circuit.
        Assert.DoesNotContain("@on", sheet.Markup, StringComparison.Ordinal);
    }
}

/// <summary>The wait line says after a while that it can take a while.</summary>
public class BusyActionsTests : UiTestContext
{
    [Fact]
    public void The_line_adds_that_it_can_take_a_while_only_after_a_while()
    {
        var cut = Render<BusyActions>(p => p
            .Add(b => b.Busy, true)
            .Add(b => b.Text, "Deleting the values.")
            .Add(b => b.LongAfter, TimeSpan.FromMilliseconds(50))
            .AddChildContent("<button type=\"button\">x</button>"));

        Assert.Equal("Deleting the values.", cut.Find(".busy-actions__wait").TextContent.Trim());
        cut.WaitForAssertion(() => Assert.Equal("Deleting the values. This can take a while.",
            cut.Find(".busy-actions__wait").TextContent.Trim()));
    }

    [Fact]
    public void Not_busy_shows_only_the_buttons()
    {
        var cut = Render<BusyActions>(p => p
            .Add(b => b.Busy, false)
            .Add(b => b.Text, "Deleting the values.")
            .AddChildContent("<button type=\"button\">x</button>"));

        Assert.Empty(cut.FindAll("[data-busy]"));
        Assert.False(cut.Find(".busy-actions__buttons").HasAttribute("inert"));
        Assert.Equal("", cut.Find(".busy-actions__wait").TextContent.Trim());
    }
}
