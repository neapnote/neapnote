using Microsoft.Playwright;

namespace Neapnote.E2E.Tests;

/// <summary>A DevHost of its own with large text: the tour tests change language and text size.</summary>
public sealed class TourDevHostFixture : DevHostFixture
{
    protected override async Task PrepareAsync()
    {
        var context = await Browser.NewContextAsync(new() { Locale = "en-US" });
        var page = await context.NewPageAsync();
        await page.GotoAsync(BaseUrl + "/settings");
        var large = page.Locator("[data-tour=settings-appearance] input[role=switch]");
        // The prerendered page shows before the circuit runs: tap until the theme follows.
        for (var attempt = 0; attempt < 40 && await FontSizeAsync(page) < 20; attempt++)
        {
            await large.ClickAsync();
            await page.WaitForTimeoutAsync(400);
        }

        Assert.True(await FontSizeAsync(page) >= 20, "large text is not on");
        await context.DisposeAsync();
    }

    private static Task<double> FontSizeAsync(IPage page) =>
        page.EvaluateAsync<double>("() => parseFloat(getComputedStyle(document.body).fontSize)");
}

[CollectionDefinition(Name)]
public sealed class TourDevHostCollection : ICollectionFixture<TourDevHostFixture>
{
    public const string Name = "Tour DevHost";
}

/// <summary>The detailed tour with large text on a narrow phone: the buttons stay in the card, every text begins at its top.</summary>
[Collection(TourDevHostCollection.Name)]
public sealed class TourTests(TourDevHostFixture host)
{
    private const string Measure = """
        () => {
            const card = document.querySelector(".tour__card").getBoundingClientRect();
            const problems = [];
            for (const button of document.querySelectorAll(".tour__actions button")) {
                const r = button.getBoundingClientRect();
                if (r.top < card.top || r.bottom > card.bottom) problems.push(`${button.textContent} outside the card by ${Math.max(card.top - r.top, r.bottom - card.bottom)} px`);
                if (r.height < 48) problems.push(`${button.textContent} is ${r.height} px high`);
            }
            const title = document.querySelector(".tour__card h2").getBoundingClientRect();
            const count = document.querySelector(".tour__count").getBoundingClientRect();
            if (title.top < count.bottom - 1 || title.top < card.top) problems.push("the text does not begin at its top");
            if (document.querySelector(".tour__card").scrollWidth > document.querySelector(".tour__card").clientWidth) problems.push("the card scrolls sideways");
            return problems;
        }
        """;

    [E2EFact]
    public Task In_german_every_step_keeps_its_buttons_in_view() => WalkAsync("Deutsch");

    [E2EFact]
    public Task In_spanish_every_step_keeps_its_buttons_in_view() => WalkAsync("Español");

    private async Task WalkAsync(string language)
    {
        var context = await host.Browser.NewContextAsync(new()
        {
            ViewportSize = new() { Width = 360, Height = 740 },
            Locale = "en-US",
            ReducedMotion = ReducedMotion.Reduce,
        });
        try
        {
            var page = await context.NewPageAsync();
            await page.GotoAsync(host.BaseUrl + "/settings");
            var choice = page.Locator("[data-tour=settings-appearance] .choice", new() { HasText = language });
            for (var attempt = 0; attempt < 40 && await choice.GetAttributeAsync("aria-checked") != "true"; attempt++)
            {
                await choice.ClickAsync();
                await page.WaitForTimeoutAsync(250);
            }

            await page.Locator("[data-tour=settings-tour]").ClickAsync();
            await page.Locator(".tour-choice__option").Last.ClickAsync();

            var problems = new List<string>();
            var scrolled = 0;
            var segments = page.Locator(".tour__progress span");
            await segments.First.WaitForAsync();
            var steps = await segments.CountAsync();
            for (var step = 0; step < steps; step++)
            {
                await Assertions.Expect(segments.Nth(step)).ToHaveClassAsync("tour__segment--current");
                await page.Locator(".tour[data-target=found]:not([data-phase])").WaitForAsync();
                await page.WaitForTimeoutAsync(300);
                problems.AddRange((await page.EvaluateAsync<string[]>(Measure)).Select(p => $"step {step + 1}: {p}"));

                // Leave the step scrolled to its end, wherever this version scrolls.
                scrolled += await page.EvaluateAsync<int>(
                    "() => { let n = 0; for (const e of document.querySelectorAll('.tour__card, .tour__card > *')) { e.scrollTop = 9999; n += e.scrollTop > 0 ? 1 : 0; } return n; }");

                // By script: a real click would scroll a hidden button into view first.
                await page.Locator(".tour__actions .button--primary").EvaluateAsync("b => b.click()");
            }

            Assert.Empty(problems);
            Assert.True(scrolled > 0, "no step is longer than the card: the test proves nothing");
            await Assertions.Expect(page.Locator(".tour__card")).ToHaveCountAsync(0);
        }
        finally
        {
            await context.DisposeAsync();
        }
    }
}
