using Microsoft.Playwright;

namespace Neapnote.E2E.Tests;

/// <summary>
/// Scrolling over a slider on "Today" must never record or change a value; a tap or a horizontal drag does
/// (rangegesture.js). Touches go through the Chrome DevTools protocol, like a finger in the Android WebView.
/// The slider is "Overall exertion" (0–10), the only one after the default onboarding.
/// </summary>
[Collection(DevHostCollection.Name)]
public sealed class SliderTouchTests(DevHostFixture host) : IAsyncLifetime
{
    private IPage _page = null!;
    private ICDPSession _touch = null!;

    private ILocator Slider => _page.Locator(".scale-slider").First;

    private ILocator Surface => Slider.Locator("[data-range-gesture]");

    /// <summary>The part of the surface the value is measured on; the same size with and without a value.</summary>
    private ILocator Scale => Slider.Locator("[data-range-scale]");

    private ILocator Plus => Slider.Locator(".scale-slider__step--up");

    private ILocator Minus => Slider.Locator(".scale-slider__step--down");

    public async Task InitializeAsync()
    {
        if (!E2EFactAttribute.Enabled)
        {
            return;
        }

        _page = await host.NewPhonePageAsync();
        _touch = await _page.Context.NewCDPSessionAsync(_page);
        await _page.GotoAsync(host.BaseUrl + "/");
        await Surface.WaitForAsync();

        // The prerendered slider shows before the circuit runs; touch counts once the layout has loaded rangegesture.js.
        await _page.WaitForFunctionAsync(
            "() => performance.getEntriesByType('resource').some(e => e.name.includes('rangegesture'))");
        await _page.WaitForTimeoutAsync(300);
        await ClearAsync();
    }

    public async Task DisposeAsync()
    {
        if (_page is not null)
        {
            await _page.Context.DisposeAsync();
        }
    }

    [E2EFact]
    public async Task A_tap_records_the_value_under_the_finger_and_the_left_edge_the_minimum()
    {
        var box = await PlaceAsync();
        await TapAsync(box.X + box.Width * 0.6, Middle(box));
        Assert.Equal("6", await ValueAsync());

        await ClearAsync();
        box = await PlaceAsync();
        await TapAsync(box.X + 3, Middle(box));
        Assert.Equal("0", await ValueAsync());
    }

    [E2EFact]
    public async Task Scrolling_over_an_empty_slider_records_nothing()
    {
        var box = await PlaceAsync();
        var x = box.X + box.Width * 0.6;
        var before = await ScrollTopAsync();

        await SwipeAsync(Line((x, Middle(box)), (x, Middle(box) - 200), 8));

        Assert.Equal("–", await ValueAsync());
        Assert.True(await ScrollTopAsync() > before, "the page should have scrolled");

        box = await PlaceAsync();
        await SwipeAsync(Line((x, Middle(box)), (x, Middle(box) - 200), 3));
        Assert.Equal("–", await ValueAsync());
    }

    [E2EFact]
    public async Task Scrolling_over_a_slider_with_a_value_keeps_it()
    {
        var box = await PlaceAsync();
        await TapAsync(box.X + box.Width * 0.2, Middle(box));
        Assert.Equal("2", await ValueAsync());

        box = await PlaceAsync();
        var x = box.X + box.Width * 0.8;
        var before = await ScrollTopAsync();
        await SwipeAsync(Line((x, Middle(box)), (x, Middle(box) - 200), 8));

        Assert.Equal("2", await ValueAsync());
        Assert.True(await ScrollTopAsync() > before, "the page should have scrolled");
    }

    [E2EFact]
    public async Task The_direction_is_decided_once_per_gesture()
    {
        var box = await PlaceAsync();
        var y = Middle(box);
        await SwipeAsync(Line((box.X + box.Width * 0.2, y), (box.X + box.Width * 0.5, y), 6));
        Assert.Equal("5", await ValueAsync());

        // Sideways first: the value follows the finger, a later vertical move neither scrolls nor changes it.
        box = await PlaceAsync();
        y = Middle(box);
        var before = await ScrollTopAsync();
        var x = box.X + box.Width * 0.7;
        await SwipeAsync([.. Line((box.X + box.Width * 0.5, y), (x, y + 4), 4), .. Line((x, y + 4), (x, y - 150), 6)]);
        Assert.Equal("7", await ValueAsync());
        Assert.Equal(before, await ScrollTopAsync());

        // Upwards first: a later sideways move changes nothing.
        box = await PlaceAsync();
        y = Middle(box);
        await SwipeAsync([.. Line((x, y), (x, y - 30), 4), .. Line((x, y - 30), (box.X + box.Width * 0.1, y - 30), 6)]);
        Assert.Equal("7", await ValueAsync());
    }

    [E2EFact]
    public async Task A_click_without_a_finger_records_nothing()
    {
        await PlaceAsync();

        // element.click() has detail 0, like a click from the keyboard or an accessibility service.
        await Slider.Locator("input[type=range]").EvaluateAsync("el => el.click()");
        await _page.WaitForTimeoutAsync(300);
        Assert.Equal("–", await ValueAsync());

        // A click in the middle that no pointer-down on the slider preceded.
        await Surface.EvaluateAsync("""
            el => {
                const r = el.getBoundingClientRect();
                el.dispatchEvent(new MouseEvent("click", { bubbles: true, detail: 1, clientX: r.left + r.width / 2, clientY: r.top + r.height / 2 }));
            }
            """);
        await _page.WaitForTimeoutAsync(300);
        Assert.Equal("–", await ValueAsync());
    }

    [E2EFact]
    public async Task Minus_and_plus_change_the_value_by_one_step()
    {
        var box = await PlaceAsync();
        await TapAsync(box.X + box.Width * 0.6, Middle(box));
        Assert.Equal("6", await ValueAsync());

        await TapOnAsync(Plus);
        Assert.Equal("7", await ValueAsync());
        await TapOnAsync(Minus);
        Assert.Equal("6", await ValueAsync());
        await TapOnAsync(Minus);
        Assert.Equal("5", await ValueAsync());
    }

    [E2EFact]
    public async Task Scrolling_that_starts_on_plus_changes_nothing()
    {
        var box = await PlaceAsync();
        await TapAsync(box.X + box.Width * 0.6, Middle(box));
        Assert.Equal("6", await ValueAsync());

        await PlaceAsync();
        var plus = (await Plus.BoundingBoxAsync())!;
        var x = plus.X + plus.Width / 2;
        var before = await ScrollTopAsync();
        await SwipeAsync(Line((x, Middle(plus)), (x, Middle(plus) - 200), 8));

        Assert.Equal("6", await ValueAsync());
        Assert.True(await ScrollTopAsync() > before, "the page should have scrolled");
    }

    [E2EFact]
    public async Task The_edges_of_the_card_beside_an_empty_slider_record_nothing()
    {
        await PlaceAsync();
        var surface = (await Surface.BoundingBoxAsync())!;

        await TapAsync(surface.X - 6, Middle(surface));
        Assert.Equal("–", await ValueAsync());
        await TapAsync(surface.X + surface.Width + 6, Middle(surface));
        Assert.Equal("–", await ValueAsync());
    }

    /// <summary>The drawn track gets shorter with the first value; the value under the finger must not jump with it.</summary>
    [E2EFact]
    public async Task The_first_drag_on_an_empty_slider_follows_the_finger()
    {
        var box = await PlaceAsync();
        var y = Middle(box);
        await TouchAsync("touchStart", box.X + box.Width * 0.13, y);
        await TouchAsync("touchMove", box.X + box.Width * 0.2, y);
        Assert.Equal("2", await ValueAsync());
        await TouchAsync("touchMove", box.X + box.Width * 0.201, y);
        Assert.Equal("2", await ValueAsync());
        await TouchAsync("touchEnd");
        Assert.Equal(box.Width, (await Scale.BoundingBoxAsync())!.Width, 0.5);
    }

    [E2EFact]
    public async Task A_long_press_on_the_value_selects_nothing_and_the_slider_still_drags()
    {
        var box = await PlaceAsync();
        await TapAsync(box.X + box.Width * 0.6, Middle(box));
        Assert.Equal("6", await ValueAsync());

        box = await PlaceAsync();
        var value = (box.X + 19, Middle(box));
        await TouchAsync("touchStart", value.Item1, value.Item2);
        await _page.WaitForTimeoutAsync(800);
        await TouchAsync("touchEnd");
        await _page.WaitForTimeoutAsync(200);
        Assert.Equal("", await _page.EvaluateAsync<string>("() => getSelection().toString()"));

        // Headless Chromium selects nothing on a long press anyway, so this alone proves little (a real device does).
        // A mouse double click selects a word wherever selecting is allowed, also headless.
        await _page.Mouse.DblClickAsync((float)value.Item1, (float)value.Item2);
        Assert.Equal("", await _page.EvaluateAsync<string>("() => getSelection().toString()"));

        box = await PlaceAsync();
        await SwipeAsync(Line((box.X + box.Width * 0.3, Middle(box)), (box.X + box.Width * 0.8, Middle(box)), 6));
        Assert.Equal("8", await ValueAsync());
    }

    [E2EFact]
    public async Task Plus_ticks_once_and_stays_quiet_at_the_maximum()
    {
        var box = await PlaceAsync();
        await TapAsync(box.X + box.Width * 0.9, Middle(box));
        Assert.Equal("9", await ValueAsync());
        await _page.EvaluateAsync("""
            async () => {
                window.felt = [];
                const url = performance.getEntriesByType("resource").find(e => e.name.includes("haptics")).name;
                const haptics = await import(url);
                haptics.start({ invokeMethodAsync: (_, kind) => { window.felt.push(kind); return Promise.resolve(); } }, true);
            }
            """);

        await TapOnAsync(Plus);
        Assert.Equal("10", await ValueAsync());
        Assert.Equal("tick", await _page.EvaluateAsync<string>("() => window.felt.join()"));

        await TapOnAsync(Plus);
        Assert.Equal("10", await ValueAsync());
        Assert.Equal("tick", await _page.EvaluateAsync<string>("() => window.felt.join()"));
    }

    private async Task TapOnAsync(ILocator target)
    {
        await PlaceAsync();
        var box = (await target.BoundingBoxAsync())!;
        await TapAsync(box.X + box.Width / 2, Middle(box));
    }

    private static double Middle(LocatorBoundingBoxResult box) => box.Y + box.Height / 2;

    private static List<(double X, double Y)> Line((double X, double Y) from, (double X, double Y) to, int steps) =>
        Enumerable.Range(0, steps + 1)
            .Select(i => (from.X + (to.X - from.X) * i / steps, from.Y + (to.Y - from.Y) * i / steps))
            .ToList();

    private async Task<LocatorBoundingBoxResult> PlaceAsync()
    {
        await Scale.EvaluateAsync("el => el.scrollIntoView({ block: 'center' })");
        await _page.WaitForTimeoutAsync(300);
        return await Scale.BoundingBoxAsync() ?? throw new InvalidOperationException("The slider is not visible.");
    }

    private async Task<string> ValueAsync()
    {
        await _page.WaitForTimeoutAsync(400);
        return (await Slider.Locator("output").TextContentAsync() ?? "").Trim();
    }

    private Task<int> ScrollTopAsync() =>
        _page.EvaluateAsync<int>("() => Math.round(document.scrollingElement.scrollTop)");

    private async Task ClearAsync()
    {
        var clear = Slider.Locator(".scale-slider__reset");
        if (await clear.IsEnabledAsync())
        {
            await clear.ClickAsync();
        }

        await Assertions.Expect(Slider.Locator("output")).ToHaveTextAsync("–");
    }

    private async Task TapAsync(double x, double y)
    {
        await TouchAsync("touchStart", x, y);
        await TouchAsync("touchEnd");
    }

    private async Task SwipeAsync(List<(double X, double Y)> points)
    {
        await TouchAsync("touchStart", points[0].X, points[0].Y);
        foreach (var (x, y) in points.Skip(1))
        {
            await TouchAsync("touchMove", x, y);
            await _page.WaitForTimeoutAsync(16);
        }

        await TouchAsync("touchEnd");
    }

    private Task TouchAsync(string type, double x = 0, double y = 0) =>
        _touch.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object>
        {
            ["type"] = type,
            ["touchPoints"] = type == "touchEnd" ? Array.Empty<object>() : new object[] { new Dictionary<string, object> { ["x"] = x, ["y"] = y } },
        });
}
