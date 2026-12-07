using Bunit;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Ui.Components;
using Neapnote.Ui.Health;
using AnalysisPage = Neapnote.Ui.Pages.Analysis;

namespace Neapnote.Ui.Tests.Analysis;

/// <summary>The analysis page with the real service and engine. "Now" is 2026-10-28 09:00 UTC.</summary>
public class AnalysisPageTests : UiTestContext
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private const string Disclaimer = "These are statistical patterns in your own entries, not a medical assessment. "
                                      + "Discuss possible connections with your doctor.";

    private void SeedDays(int count)
    {
        for (var i = 1; i <= count; i++)
        {
            var entry = Entry.Create(Clock.Today().AddDays(-i), new EnergyPayload { Overall = 3 }, Clock);
            EntryRepository.Entries[entry.Id] = entry;
        }
    }

    private void SeedCrash(int daysAgo, int hour = 9)
    {
        var start = new DateTimeOffset(Clock.Today().AddDays(-daysAgo).ToDateTime(new TimeOnly(hour, 0)), TimeSpan.Zero);
        var entry = Entry.Create(Clock.Today().AddDays(-daysAgo), new CrashPayload { StartUtc = start, EndUtc = start.AddHours(1) }, Clock);
        EntryRepository.Entries[entry.Id] = entry;
    }

    private IRenderedComponent<AnalysisPage> RenderLoaded()
    {
        var cut = Render<AnalysisPage>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".analysis-lock, .analysis-empty, .hint")), Timeout);
        AssertMethodLink(cut);
        return cut;
    }

    /// <summary>The way to the explanation stands under the disclaimer in every state.</summary>
    private static void AssertMethodLink(IRenderedComponent<AnalysisPage> cut)
    {
        var link = cut.Find(".analysis-disclaimer + a");
        Assert.Equal("analysis/method", link.GetAttribute("href"));
        Assert.Equal("How the analysis works", link.TextContent.Trim());
    }

    private static string Text(IRenderedComponent<AnalysisPage> cut, string selector) => cut.Find(selector).TextContent.Trim();

    [Fact]
    public void Locked_with_days_open_shows_a_bar_and_the_crashes_in_a_neutral_line()
    {
        SeedDays(10);
        SeedCrash(20);

        var cut = RenderLoaded();

        Assert.Equal(Disclaimer, Text(cut, ".analysis-disclaimer p"));
        AssertMethodLink(cut);
        Assert.Equal("Hints appear once there are enough entries.", Text(cut, ".analysis-lock h2"));
        Assert.Equal("Recorded days: 10 of 28", Text(cut, ".analysis-lock__label"));
        Assert.Equal("10", cut.Find("[role=progressbar]").GetAttribute("aria-valuenow"));
        Assert.Equal("So far 1 crash is recorded. Hints need at least 3.", Text(cut, ".analysis-lock__crashes"));
        Assert.Empty(cut.FindAll(".analysis-note"));
    }

    [Theory]
    [InlineData(0, "No crash recorded so far. Hints need at least 3.")]
    [InlineData(2, "So far 2 crashes are recorded. Hints need at least 3.")]
    public void Reached_days_show_as_reached_never_as_zero_missing(int crashes, string line)
    {
        SeedDays(30);
        for (var i = 0; i < crashes; i++)
        {
            SeedCrash(40 + 10 * i);
        }

        var cut = RenderLoaded();

        Assert.Equal("30 recorded days, enough for hints.", Text(cut, ".analysis-lock__done span"));
        Assert.Empty(cut.FindAll("[role=progressbar]"));
        Assert.Equal(line, Text(cut, ".analysis-lock__crashes"));
        Assert.DoesNotContain(" 0 ", cut.Find(".analysis-lock").TextContent.Replace("0 of", ""));
    }

    [Fact]
    public void Enough_crashes_leave_only_the_days()
    {
        SeedDays(5);
        SeedCrash(10);
        SeedCrash(20);
        SeedCrash(30);

        var cut = RenderLoaded();

        Assert.Equal("Recorded days: 5 of 28", Text(cut, ".analysis-lock__label"));
        Assert.Empty(cut.FindAll(".analysis-lock__crashes"));
    }

    [Fact]
    public void Crashes_beginning_on_the_same_day_count_once_in_the_text()
    {
        SeedDays(10);
        SeedCrash(20, hour: 8);
        SeedCrash(20, hour: 18);
        SeedCrash(30);

        var cut = RenderLoaded();

        Assert.Equal("So far 2 crashes are recorded. Hints need at least 3.", Text(cut, ".analysis-lock__crashes"));
    }

    [Fact]
    public async Task With_the_crash_module_off_a_line_says_that_recorded_crashes_still_count()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(Settings.Current.Modules.Select(m => m.Module == ModuleId.Crash ? m with { Enabled = false } : m).ToList());
        SeedDays(10);
        SeedCrash(20);

        var cut = RenderLoaded();

        Assert.Equal("Crashes are recorded with the “Crash” module. It is switched off. Crashes recorded earlier still count.",
            Text(cut, ".analysis-note"));
        Assert.Equal("So far 1 crash is recorded. Hints need at least 3.", Text(cut, ".analysis-lock__crashes"));
    }

    [Fact]
    public void While_loading_the_line_stays_empty_for_half_a_second_then_shows_the_spinner()
    {
        var gate = new TaskCompletionSource();
        EntryRepository.AnalysisGate = gate;

        var cut = Render<AnalysisPage>();

        Assert.Equal(TimeSpan.FromMilliseconds(500), AnalysisPage.ShowWaitAfter);
        Assert.Equal(HealthWaitText.LongAfter, cut.FindComponent<WaitLine>().Instance.LongAfter);
        Assert.Equal(TimeSpan.FromSeconds(5), HealthWaitText.LongAfter);
        Assert.Equal("", Text(cut, ".analysis-wait"));
        Assert.Equal(Disclaimer, Text(cut, ".analysis-disclaimer p"));
        AssertMethodLink(cut);
        cut.WaitForAssertion(() => Assert.Equal("Your entries are being analysed …", Text(cut, ".analysis-wait")), Timeout);
        Assert.NotNull(cut.Find(".analysis-wait .health-readout__spinner"));

        gate.SetResult();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".analysis-lock")), Timeout);
        Assert.Empty(cut.FindAll(".analysis-wait"));
    }

    [Fact]
    public void A_failure_offers_to_try_again()
    {
        EntryRepository.FailWith = new InvalidOperationException("disk");

        var cut = Render<AnalysisPage>();
        cut.WaitForAssertion(() => Assert.Equal("The analysis could not be loaded.", Text(cut, "[role=alert]")), Timeout);
        Assert.Equal(Disclaimer, Text(cut, ".analysis-disclaimer p"));
        AssertMethodLink(cut);

        EntryRepository.FailWith = null;
        cut.Find("button.button").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".analysis-lock")), Timeout);
        Assert.Empty(cut.FindAll("[role=alert]"));
    }
}
