using Microsoft.Playwright;

namespace Neapnote.E2E.Tests;

/// <summary>
/// "Back to top" on the seeded analysis page: it shows only when the reader scrolls back up (about 48 px) far down the
/// page, hides on scrolling down, and is neither visible nor focusable while hidden. The end of the page stays clear.
/// </summary>
[Collection(SeededDevHostCollection.Name)]
public sealed class BackToTopTests(SeededDevHostFixture host) : IAsyncLifetime
{
    private IPage _page = null!;

    public async Task InitializeAsync()
    {
        if (!E2EFactAttribute.Enabled)
        {
            return;
        }

        _page = await OpenAsync(ReducedMotion.NoPreference);
    }

    public async Task DisposeAsync()
    {
        if (_page is not null)
        {
            await _page.Context.DisposeAsync();
        }
    }

    private async Task<IPage> OpenAsync(ReducedMotion motion)
    {
        var context = await host.Browser.NewContextAsync(new()
        {
            ViewportSize = new() { Width = 360, Height = 560 },
            IsMobile = true,
            HasTouch = true,
            Locale = "en-US",
            ReducedMotion = motion,
        });
        var page = await context.NewPageAsync();
        await page.GotoAsync(host.BaseUrl + "/analysis");
        await page.Locator(".hint").First.WaitForAsync(new() { Timeout = 120_000 });
        // The button is wired up after the first interactive render; the prerendered markup is inert already.
        await page.Locator("button.back-to-top[data-attached]").WaitForAsync(new() { State = WaitForSelectorState.Attached });
        return page;
    }

    private static ILocator Button(IPage page) => page.Locator("button.back-to-top");

    private static async Task ScrollToAsync(IPage page, double y)
    {
        await page.EvaluateAsync("y => window.scrollTo(0, y)", y);
        // Two frames: the scroll event, then the button's animation-frame update.
        await page.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
    }

    private static Task<double> MaxScrollAsync(IPage page) =>
        page.EvaluateAsync<double>("() => document.documentElement.scrollHeight - window.innerHeight");

    private static Task<bool> TakesFocusAsync(IPage page) =>
        page.EvaluateAsync<bool>("() => { const b = document.querySelector('.back-to-top'); b.focus(); return document.activeElement === b; }");

    private static async Task AssertHiddenAsync(IPage page)
    {
        await Assertions.Expect(Button(page)).ToBeHiddenAsync();
        Assert.True(await page.EvaluateAsync<bool>("() => document.querySelector('.back-to-top').inert"));
        Assert.False(await TakesFocusAsync(page));
    }

    [E2EFact]
    public async Task It_appears_on_scrolling_up_and_disappears_on_scrolling_down()
    {
        var max = await MaxScrollAsync(_page);
        var viewport = 560.0;
        Assert.True(max > viewport * 2 + 300, $"the seeded analysis page is too short to test ({max} px of scrolling)");

        var low = max - 100;
        await ScrollToAsync(_page, viewport * 2 + 50);
        await ScrollToAsync(_page, low);
        await AssertHiddenAsync(_page);

        // A small step back up while reading: still hidden.
        await ScrollToAsync(_page, low - 20);
        await AssertHiddenAsync(_page);

        // Further up: it appears and takes the focus.
        await ScrollToAsync(_page, low - 60);
        await Assertions.Expect(Button(_page)).ToBeVisibleAsync();
        Assert.True(await TakesFocusAsync(_page));

        // Down again: gone.
        await ScrollToAsync(_page, low - 30);
        await AssertHiddenAsync(_page);
    }

    [E2EFact]
    public async Task It_stays_hidden_near_the_top_of_the_page()
    {
        await ScrollToAsync(_page, 900);
        await ScrollToAsync(_page, 700);
        await AssertHiddenAsync(_page);
    }

    [E2EFact]
    public async Task The_end_of_the_page_stays_clear_of_the_button()
    {
        await ScrollToAsync(_page, await MaxScrollAsync(_page));
        // Where the shown button's top edge sits (without the hidden state's offset), against the last content.
        var gap = await _page.EvaluateAsync<double>(
            "() => { const b = document.querySelector('.back-to-top'); const s = document.querySelector('.back-to-top-spacer');"
            + " const top = window.innerHeight - parseFloat(getComputedStyle(b).bottom) - b.offsetHeight;"
            + " return top - s.previousElementSibling.getBoundingClientRect().bottom; }");
        Assert.True(gap >= 0, $"the button covers the end of the page by {-gap} px");
    }

    [E2EFact]
    public async Task With_reduced_motion_it_appears_without_a_transition()
    {
        var page = await OpenAsync(ReducedMotion.Reduce);
        try
        {
            var max = await MaxScrollAsync(page);
            await ScrollToAsync(page, max - 100);
            await ScrollToAsync(page, max - 160);
            await Assertions.Expect(Button(page)).ToBeVisibleAsync();
            var duration = await page.EvaluateAsync<string>("() => getComputedStyle(document.querySelector('.back-to-top')).transitionDuration");
            Assert.Equal("0s", duration);
        }
        finally
        {
            await page.Context.DisposeAsync();
        }
    }
}
