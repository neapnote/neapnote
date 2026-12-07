using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Ui.Pages;
using Neapnote.Ui.Tour;

namespace Neapnote.Ui.Tests.Tour;

public class TourHostTests : UiTestContext
{
    private TourState State => Services.GetRequiredService<TourState>();

    private string Address => Services.GetRequiredService<NavigationManager>().Uri;

    private static void Click(IRenderedComponent<TourHost> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text).Click();

    private async Task<IRenderedComponent<TourHost>> StartAsync(TourKind kind)
    {
        await Settings.EnsureLoadedAsync();
        var cut = Render<TourHost>();
        await cut.InvokeAsync(() => State.Start(kind));
        return cut;
    }

    [Fact]
    public void Nothing_is_shown_while_no_tour_runs()
    {
        var cut = Render<TourHost>();

        Assert.Empty(cut.FindAll(".tour__card"));
    }

    [Fact]
    public async Task Next_and_back_walk_the_steps_and_follow_the_screens()
    {
        var cut = await StartAsync(TourKind.Short);
        Assert.Contains("Step 1 of 5", cut.Find(".tour__count").TextContent);
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Trim() == "Back");

        Click(cut, "Next");
        Click(cut, "Next");
        Click(cut, "Next");
        Assert.Contains("Step 4 of 5", cut.Find(".tour__count").TextContent);
        Assert.EndsWith("/history", Address);

        Click(cut, "Back");
        Assert.Contains("Step 3 of 5", cut.Find(".tour__count").TextContent);
        Assert.EndsWith("/", Address);
    }

    [Fact]
    public async Task The_last_step_finishes_on_today()
    {
        var cut = await StartAsync(TourKind.Short);
        Click(cut, "Next");
        Click(cut, "Next");
        Click(cut, "Next");
        Click(cut, "Next");
        Assert.EndsWith("/settings", Address);

        Click(cut, "Done");

        Assert.False(State.IsRunning);
        Assert.Empty(cut.FindAll(".tour__card"));
        Assert.EndsWith("/", Address);
    }

    [Fact]
    public async Task End_stops_the_tour_from_any_step()
    {
        var cut = await StartAsync(TourKind.Detailed);
        Click(cut, "Next");

        Click(cut, "End tour");

        Assert.False(State.IsRunning);
        Assert.EndsWith("/", Address);
    }

    [Fact]
    public async Task The_back_button_of_the_system_ends_the_tour_through_the_close_event()
    {
        var cut = await StartAsync(TourKind.Short);
        Click(cut, "Next");
        Click(cut, "Next");
        Click(cut, "Next");

        cut.Find("dialog").TriggerEvent("onclose", EventArgs.Empty);

        Assert.False(State.IsRunning);
        Assert.EndsWith("/", Address);
    }

    [Fact]
    public async Task The_step_changes_only_after_the_fade_and_fast_taps_do_not_add_up()
    {
        var tour = JSInterop.SetupModule("./_content/Neapnote.Ui/js/tour.js");
        tour.Mode = JSRuntimeMode.Loose;
        var leave = tour.SetupVoid("leave", _ => true);
        var cut = await StartAsync(TourKind.Short);

        Click(cut, "Next");
        Click(cut, "Next");

        Assert.Equal(0, State.StepIndex);
        Assert.Single(leave.Invocations);

        leave.SetVoidResult();

        cut.WaitForAssertion(() => Assert.Equal(1, State.StepIndex));
        cut.WaitForAssertion(() => Assert.False(cut.FindAll("button").Single(b => b.TextContent.Trim() == "Next").HasAttribute("aria-disabled")));
    }

    [Fact]
    public async Task Ending_works_during_the_fade()
    {
        var tour = JSInterop.SetupModule("./_content/Neapnote.Ui/js/tour.js");
        tour.Mode = JSRuntimeMode.Loose;
        var leave = tour.SetupVoid("leave", _ => true);
        var cut = await StartAsync(TourKind.Short);

        Click(cut, "Next");
        Click(cut, "End tour");
        Assert.False(State.IsRunning);

        await cut.InvokeAsync(() => leave.SetVoidResult());

        Assert.False(State.IsRunning);

        // The card had already gone, so there was nothing left to fade.
        Assert.Empty(tour.Invocations["fadeOut"]);
    }

    [Fact]
    public async Task A_change_of_screen_and_a_step_on_the_same_screen_fade_differently()
    {
        var tour = JSInterop.SetupModule("./_content/Neapnote.Ui/js/tour.js");
        tour.Mode = JSRuntimeMode.Loose;
        var cut = await StartAsync(TourKind.Short);

        Click(cut, "Next");
        Click(cut, "Next");
        Click(cut, "Next");

        var sameScreen = tour.Invocations["leave"].Select(i => (bool)i.Arguments[1]!).ToList();
        Assert.Equal([true, true, false], sameScreen);
    }

    [Fact]
    public async Task The_progress_has_one_segment_per_step_and_marks_where_the_tour_stands()
    {
        var cut = await StartAsync(TourKind.Detailed);
        Click(cut, "Next");
        Click(cut, "Next");

        var segments = cut.FindAll(".tour__progress span");
        Assert.Equal(State.StepCount, segments.Count);
        Assert.Equal(2, cut.FindAll(".tour__segment--done").Count);
        Assert.Equal("tour__segment--current", segments[2].ClassName);
        Assert.Equal("true", cut.Find(".tour__progress").GetAttribute("aria-hidden"));
    }

    [Fact]
    public async Task The_fade_knows_whether_the_tour_goes_forward_or_back()
    {
        var tour = JSInterop.SetupModule("./_content/Neapnote.Ui/js/tour.js");
        tour.Mode = JSRuntimeMode.Loose;
        var cut = await StartAsync(TourKind.Short);

        Click(cut, "Next");
        Click(cut, "Next");
        Click(cut, "Back");

        var forward = tour.Invocations["leave"].Select(i => (bool)i.Arguments[2]!).ToList();
        Assert.Equal([true, true, false], forward);
    }

    [Fact]
    public async Task Ending_fades_the_tour_out_before_it_ends()
    {
        var tour = JSInterop.SetupModule("./_content/Neapnote.Ui/js/tour.js");
        tour.Mode = JSRuntimeMode.Loose;
        var fadeOut = tour.SetupVoid("fadeOut", _ => true);
        var cut = await StartAsync(TourKind.Short);

        Click(cut, "End tour");
        Click(cut, "Next");

        Assert.True(State.IsRunning);
        Assert.Equal(0, State.StepIndex);
        Assert.Single(fadeOut.Invocations);

        await cut.InvokeAsync(() => fadeOut.SetVoidResult());

        cut.WaitForAssertion(() => Assert.False(State.IsRunning));
        Assert.Empty(tour.Invocations["leave"]);
    }

    [Fact]
    public async Task Done_on_the_last_step_fades_out_as_well()
    {
        var tour = JSInterop.SetupModule("./_content/Neapnote.Ui/js/tour.js");
        tour.Mode = JSRuntimeMode.Loose;
        var cut = await StartAsync(TourKind.Short);
        while (!State.IsLast)
        {
            Click(cut, "Next");
        }

        Click(cut, "Done");

        Assert.Single(tour.Invocations["fadeOut"]);
        Assert.False(State.IsRunning);
    }

    [Fact]
    public async Task The_start_closes_the_curtain_before_it_goes_to_the_first_screen()
    {
        var tour = JSInterop.SetupModule("./_content/Neapnote.Ui/js/tour.js");
        tour.Mode = JSRuntimeMode.Loose;
        var begin = tour.SetupVoid("begin", _ => true);
        await Settings.EnsureLoadedAsync();
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("settings");
        var cut = Render<TourHost>();

        await cut.InvokeAsync(() => State.Start(TourKind.Short));

        Assert.EndsWith("/settings", Address);
        Assert.Single(begin.Invocations);

        await cut.InvokeAsync(() => begin.SetVoidResult());

        cut.WaitForAssertion(() => Assert.EndsWith("/", Address));
        cut.WaitForAssertion(() => Assert.Single(tour.Invocations["show"]));
    }

    [Fact]
    public async Task A_whole_tour_writes_nothing()
    {
        var writes = Repository.Writes;
        var cut = await StartAsync(TourKind.Detailed);
        while (State.IsRunning)
        {
            Click(cut, State.IsLast ? "Done" : "Next");
        }

        Assert.Equal(writes, Repository.Writes);
        Assert.Empty(EntryRepository.Entries);
    }

    [Fact]
    public async Task The_settings_offer_both_tours_and_start_the_chosen_one()
    {
        await Settings.EnsureLoadedAsync();
        var cut = Render<SettingsPage>();

        cut.Find("[data-tour=settings-tour]").Click();
        cut.FindAll(".tour-choice__option").Last().Click();

        Assert.True(State.IsRunning);
        Assert.Equal(11, State.StepCount);
        Assert.Empty(cut.FindAll(".tour-choice"));
    }
}
