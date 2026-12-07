using Microsoft.Playwright;

namespace Neapnote.E2E.Tests;

/// <summary>
/// A DevHost with the 730-day seed with analysis effect (DevTools): /analysis shows hints and crash reviews.
/// </summary>
public class SeededDevHostFixture : DevHostFixture
{
    protected override async Task PrepareAsync()
    {
        var context = await Browser.NewContextAsync(new() { Locale = "en-US" });
        var page = await context.NewPageAsync();
        await page.GotoAsync(BaseUrl + "/dev/seed");
        var effect = page.Locator("main input[role=switch]").First;
        // The switch renders before the circuit runs: tick it until the page took it.
        for (var attempt = 0; attempt < 40 && !await effect.IsCheckedAsync(); attempt++)
        {
            await effect.ClickAsync();
            await page.WaitForTimeoutAsync(250);
        }

        await Assertions.Expect(effect).ToBeCheckedAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Generate" }).ClickAsync();
        var confirm = page.GetByRole(AriaRole.Button, new() { Name = "Delete entries and generate" });
        if (await confirm.IsVisibleAsync())
        {
            await confirm.ClickAsync();
        }

        await Assertions.Expect(page.GetByText("entries written")).ToBeVisibleAsync(new() { Timeout = 180_000 });
        await context.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class SeededDevHostCollection : ICollectionFixture<SeededDevHostFixture>
{
    public const string Name = "Seeded DevHost";
}

/// <summary>
/// Marking a feature as not relevant on the real page: hide from a hint, undo, show again from the list, and
/// the crash review's eye. Saving goes through the encrypted settings like on the phone, so the page renders while the
/// save is pending (a focus bug that bUnit with its synchronous store did not see).
/// </summary>
[Collection(SeededDevHostCollection.Name)]
public sealed class HideFeatureTests(SeededDevHostFixture host) : IAsyncLifetime
{
    private IPage _page = null!;

    public async Task InitializeAsync()
    {
        if (!E2EFactAttribute.Enabled)
        {
            return;
        }

        _page = await host.NewPhonePageAsync();
        await _page.GotoAsync(host.BaseUrl + "/analysis");
        await _page.Locator(".hint").First.WaitForAsync(new() { Timeout = 120_000 });
    }

    public async Task DisposeAsync()
    {
        if (_page is not null)
        {
            await _page.Context.DisposeAsync();
        }
    }

    /// <summary>Taps until the circuit has rendered what <paramref name="appears"/> waits for (prerendered page first).</summary>
    private async Task TapUntilAsync(ILocator target, ILocator appears)
    {
        for (var attempt = 0; attempt < 40 && await appears.CountAsync() == 0; attempt++)
        {
            await target.ClickAsync();
            await _page.WaitForTimeoutAsync(250);
        }

        await Assertions.Expect(appears.First).ToBeVisibleAsync();
    }

    private Task<string?> FocusedClassAsync() => _page.EvaluateAsync<string?>("() => document.activeElement?.className");

    [E2EFact]
    public async Task Hide_undo_and_show_again_keep_the_focus_and_leave_nothing_hidden()
    {
        await TapUntilAsync(_page.Locator(".hint__toggle").First, _page.Locator(".hint__hide button"));
        // Counted once the circuit runs: the prerendered page may still be on its way.
        var cards = await _page.Locator(".hint").CountAsync();
        var firstTitle = await _page.Locator(".hint h2").First.TextContentAsync();

        await _page.Locator(".hint__hide button").First.ClickAsync();

        var undo = _page.Locator(".hidden-undo");
        await Assertions.Expect(undo).ToBeVisibleAsync();
        await Assertions.Expect(undo.Locator("p")).ToContainTextAsync("hidden");
        await _page.WaitForFunctionAsync("() => document.activeElement?.textContent?.trim() === 'Undo'");

        await undo.Locator("button").ClickAsync();

        await Assertions.Expect(undo).ToHaveCountAsync(0);
        await Assertions.Expect(_page.Locator(".hint h2").First).ToHaveTextAsync(firstTitle!);
        // The card takes the focus after the save and the next render.
        await _page.WaitForFunctionAsync("() => document.activeElement?.classList.contains('hint')");

        // Hide again, then show it from the list at the bottom.
        await _page.Locator(".hint__toggle").First.ClickAsync();
        await _page.Locator(".hint__hide button").First.ClickAsync();
        await Assertions.Expect(undo).ToBeVisibleAsync();
        await _page.Locator(".hidden-features__toggle").ClickAsync();
        await _page.Locator(".hidden-features li button").First.ClickAsync();

        await Assertions.Expect(_page.Locator(".hidden-features")).ToHaveCountAsync(0);
        await Assertions.Expect(undo).ToHaveCountAsync(0);
        await Assertions.Expect(_page.Locator(".hint")).ToHaveCountAsync(cards);
    }

    [E2EFact]
    public async Task The_eye_in_the_crash_review_changes_its_label_and_announces_it()
    {
        // The first crash days may have too few days before them or nothing that stands out: open them until one has lines.
        var crashes = _page.Locator(".review-crash");
        await TapUntilAsync(crashes.First, _page.Locator(".review"));
        for (var i = 1; i < await crashes.CountAsync() && await _page.Locator(".review__adjust button").CountAsync() == 0; i++)
        {
            await crashes.Nth(i).ClickAsync();
        }

        await _page.Locator(".review__adjust button").First.ClickAsync();
        var eye = _page.Locator(".review__hide").First;
        var hideLabel = await eye.GetAttributeAsync("aria-label");
        Assert.StartsWith("Hide ", hideLabel);

        await eye.ClickAsync();

        await Assertions.Expect(eye).ToHaveAttributeAsync("aria-label", "Show " + hideLabel!["Hide ".Length..]);
        Assert.Null(await eye.GetAttributeAsync("aria-pressed"));
        await Assertions.Expect(_page.Locator(".review__announce")).ToContainTextAsync("hidden");
        Assert.Equal("review__hide review__hide--show", (await FocusedClassAsync())?.Trim());

        await eye.ClickAsync();
        await _page.Locator(".review__adjust button").First.ClickAsync();
        await Assertions.Expect(_page.Locator(".hidden-features")).ToHaveCountAsync(0);
    }
}
