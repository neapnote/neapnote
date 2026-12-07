using Microsoft.Playwright;

namespace Neapnote.E2E.Tests;

/// <summary>A DevHost with every card that holds a slider, on the level that shows it.</summary>
public sealed class SliderDevHostFixture : DevHostFixture
{
    protected override async Task PrepareAsync()
    {
        var context = await Browser.NewContextAsync(new() { Locale = "en-US" });
        var page = await context.NewPageAsync();
        await page.GotoAsync(BaseUrl + "/settings/modules");
        foreach (var module in new[] { "Sleep", "Movement", "Symptoms", "Pain" })
        {
            var row = page.Locator(".module-list > li").Filter(new() { Has = page.GetByText(module, new() { Exact = true }) });
            var standard = row.GetByRole(AriaRole.Radio, new() { Name = "Standard" });
            // The prerendered page shows before the circuit runs: tap until it counts.
            for (var attempt = 0; attempt < 40 && await standard.CountAsync() == 0; attempt++)
            {
                await row.Locator("input[role=switch]").ClickAsync();
                await page.WaitForTimeoutAsync(400);
            }

            for (var attempt = 0; attempt < 40 && await standard.GetAttributeAsync("aria-checked") != "true"; attempt++)
            {
                await standard.ClickAsync();
                await page.WaitForTimeoutAsync(400);
            }
        }

        await context.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class SliderDevHostCollection : ICollectionFixture<SliderDevHostFixture>
{
    public const string Name = "Slider DevHost";
}

/// <summary>The slider as drawn: what covers what, how large the targets are and whether anything runs over the edge.</summary>
[Collection(SliderDevHostCollection.Name)]
public sealed class SliderLayoutTests(SliderDevHostFixture host)
{
    private const string Measure = """
        () => {
            const textBox = (el) => { const r = document.createRange(); r.selectNodeContents(el); return r.getBoundingClientRect(); };
            const own = (el) => el.getBoundingClientRect();
            const cut = (a, b) => ({ left: Math.max(a.left, b.left), right: Math.min(a.right, b.right) });
            const hits = (a, b) => Math.min(a.right, b.right) - Math.max(a.left, b.left) > 0.5 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 0.5;
            const problems = [];
            const sliders = [...document.querySelectorAll(".scale-slider")];
            for (const s of sliders) {
                const name = s.querySelector("label").textContent + " " + s.querySelector("output").textContent;
                if (!s.classList.contains("scale-slider--unset")) {
                    const number = textBox(s.querySelector(".pill-slider__fill-value"));
                    const over = textBox(s.querySelector("output"));
                    for (const side of ["left", "right", "top", "bottom"]) {
                        if (Math.abs(number[side] - over[side]) > 0.5) problems.push(`${name}: the two drawings differ ${side} ${number[side]} ${over[side]}`);
                    }
                    const grip = cut(own(s.querySelector(".pill-slider__grip")), own(s.querySelector(".pill-slider__fill")));
                    if (grip.right - grip.left > 0 && grip.left < number.right && grip.right > number.left) problems.push(`${name}: grip over the number`);
                }
            }
            const buttons = [...document.querySelectorAll(".card button")].filter(b => getComputedStyle(b).visibility !== "hidden");
            const mine = buttons.filter(b => b.matches(".scale-slider__step, .scale-slider__reset"));
            for (const b of mine) {
                const r = own(b);
                if (r.width < 47.5 || r.height < 47.5) problems.push(`${b.ariaLabel}: ${r.width} x ${r.height}`);
                for (const other of buttons) {
                    if (other !== b && hits(r, own(other))) problems.push(`${b.ariaLabel} over ${other.ariaLabel ?? other.textContent.trim()}`);
                }
            }
            if (document.documentElement.scrollWidth > window.innerWidth) problems.push("the page is wider than the screen");
            for (const box of document.querySelectorAll(".card, .pain-editor, .selected-item")) {
                if (box.scrollWidth > box.clientWidth) problems.push(`${box.className} scrolls sideways`);
            }
            return [String(mine.length), ...problems];
        }
        """;

    // Relative luminance contrast of a glyph (its opacity mixed in) against the surface behind it.
    private const string Contrast = """
        () => {
            const rgb = (c) => c.match(/[\d.]+/g).map(Number);
            const lum = (c) => { const [r, g, b] = c.slice(0, 3).map(v => { v /= 255; return v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; }); return 0.2126 * r + 0.7152 * g + 0.0722 * b; };
            let min = 99;
            for (const svg of document.querySelectorAll(".scale-slider__step:not(:disabled) svg, .scale-slider__reset:not(:disabled) svg")) {
                let back = svg.parentElement;
                let behind = rgb(getComputedStyle(svg).backgroundColor);
                while (behind.length === 4 && behind[3] === 0) { behind = rgb(getComputedStyle(back).backgroundColor); back = back.parentElement; }
                const alpha = Number(getComputedStyle(svg).opacity);
                const front = rgb(getComputedStyle(svg).stroke).slice(0, 3).map((v, i) => v * alpha + behind[i] * (1 - alpha));
                const [a, b] = [lum(front), lum(behind)].sort((x, y) => y - x);
                min = Math.min(min, (a + 0.05) / (b + 0.05));
            }
            return min;
        }
        """;

    [E2EFact]
    public async Task Nothing_covers_the_number_and_no_target_overlaps()
    {
        var page = await host.NewPhonePageAsync();
        try
        {
            await page.GotoAsync(host.BaseUrl + "/");
            await ChooseAsync(page, "Symptoms", 2);
            await ChooseAsync(page, "Movement", 2);
            await page.Locator(".body-map__hit").First.WaitForAsync();
            for (var attempt = 0; attempt < 20 && await page.Locator(".pain-editor").CountAsync() == 0; attempt++)
            {
                await page.Locator(".body-map__hit").First.ClickAsync(new() { Force = true });
                await page.WaitForTimeoutAsync(500);
            }

            foreach (var large in new[] { false, true })
            {
                foreach (var theme in new[] { "dark", "light" })
                {
                    await page.EvaluateAsync("""
                        ([large, theme]) => {
                            document.documentElement.style.setProperty("--font-size-base", large === "true" ? "1.4rem" : "1.125rem");
                            document.documentElement.dataset.theme = theme;
                        }
                        """, new[] { large ? "true" : "false", theme });
                    foreach (var index in new[] { 0, 1, 2, 5, 10 })
                    {
                        await SetAllAsync(page, index);
                        var result = await page.EvaluateAsync<string[]>(Measure);
                        Assert.True(int.Parse(result[0], System.Globalization.CultureInfo.InvariantCulture) >= 15, "too few buttons: " + result[0]);
                        Assert.Equal([], result[1..]);
                    }

                    Assert.True(await page.EvaluateAsync<double>(Contrast) >= 3, theme + ": " + await page.EvaluateAsync<double>(Contrast));
                }
            }
        }
        finally
        {
            await page.Context.DisposeAsync();
        }
    }

    /// <summary>Chooses the first tags of a card; taps again until the circuit runs.</summary>
    private static async Task ChooseAsync(IPage page, string card, int count)
    {
        var section = page.Locator("section.card").Filter(new() { Has = page.Locator("h2", new() { HasText = card }) });
        for (var i = 0; i < count; i++)
        {
            var chip = section.Locator(".tag-chip").Nth(i);
            for (var attempt = 0; attempt < 40 && await chip.GetAttributeAsync("aria-pressed") != "true"; attempt++)
            {
                await chip.ClickAsync();
                await page.WaitForTimeoutAsync(400);
            }
        }
    }

    /// <summary>Puts every slider on its n-th step, like the gesture does.</summary>
    private static async Task SetAllAsync(IPage page, int steps)
    {
        await page.EvaluateAsync("""
            (steps) => {
                for (const input of document.querySelectorAll(".scale-slider input")) {
                    input.value = String(Number(input.min) + steps * Number(input.step));
                    input.dispatchEvent(new Event("input", { bubbles: true }));
                }
            }
            """, steps);
        await page.WaitForTimeoutAsync(1200);
    }
}
