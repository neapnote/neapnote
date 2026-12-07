using Microsoft.Playwright;

namespace Neapnote.E2E.Tests;

/// <summary>
/// Settings, "About neapnote", the privacy policy and the licences on a phone-sized screen: the way there and back, no
/// sideways scrolling of the long texts, and the Health Connect route starting at its section.
/// </summary>
[Collection(SeededDevHostCollection.Name)]
public sealed class AboutPagesTests(SeededDevHostFixture host) : IAsyncLifetime
{
    private IPage _page = null!;

    public async Task InitializeAsync()
    {
        if (!E2EFactAttribute.Enabled)
        {
            return;
        }

        var context = await host.Browser.NewContextAsync(new()
        {
            ViewportSize = new() { Width = 360, Height = 640 },
            IsMobile = true,
            HasTouch = true,
            Locale = "en-US",
        });
        _page = await context.NewPageAsync();
    }

    public async Task DisposeAsync()
    {
        if (_page is not null)
        {
            await _page.Context.DisposeAsync();
        }
    }

    [E2EFact]
    public async Task Settings_lead_to_about_and_to_the_privacy_policy_and_back()
    {
        await _page.GotoAsync(host.BaseUrl + "/settings");
        await _page.GetByRole(AriaRole.Link, new() { Name = "About neapnote" }).ClickAsync();
        await Assertions.Expect(_page.Locator("h1")).ToHaveTextAsync("About neapnote");
        await Assertions.Expect(_page.Locator(".about__email .info-row__value")).ToHaveTextAsync("neapnote@proton.me");

        await _page.GetByRole(AriaRole.Link, new() { Name = "Privacy policy" }).ClickAsync();
        await Assertions.Expect(_page.Locator("h1")).ToHaveTextAsync("Privacy policy");
        await Assertions.Expect(_page.Locator(".legal__text h2").First).ToHaveTextAsync("At a glance");
        Assert.True(await _page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth"),
            "the privacy policy scrolls sideways");

        await _page.GetByRole(AriaRole.Link, new() { Name = "Back" }).ClickAsync();
        await Assertions.Expect(_page.Locator("h1")).ToHaveTextAsync("About neapnote");
    }

    [E2EFact]
    public async Task About_leads_to_the_licences_and_a_notice_and_back_without_sideways_scrolling()
    {
        const string fitsWidth = "() => document.documentElement.scrollWidth <= window.innerWidth";
        await _page.GotoAsync(host.BaseUrl + "/settings/about");
        await _page.GetByRole(AriaRole.Link, new() { Name = "Open-source licences" }).ClickAsync();
        await Assertions.Expect(_page.Locator("h1")).ToHaveTextAsync("Open-source licences");

        await _page.Locator("details.license-text summary").First.ClickAsync();
        await Assertions.Expect(_page.Locator("details.license-text pre").First).ToBeVisibleAsync();
        Assert.True(await _page.EvaluateAsync<bool>(fitsWidth), "the licences page scrolls sideways");

        await _page.GetByRole(AriaRole.Link, new() { Name = ".NET for Android" }).ClickAsync();
        await Assertions.Expect(_page.Locator("h1")).ToHaveTextAsync(".NET for Android");
        await Assertions.Expect(_page.Locator("pre.licenses__notice")).ToContainTextAsync("THIRD - PARTY SOFTWARE NOTICES");
        Assert.True(await _page.EvaluateAsync<bool>(fitsWidth), "the notice page scrolls sideways");

        await _page.GetByRole(AriaRole.Link, new() { Name = "Back" }).ClickAsync();
        await Assertions.Expect(_page.Locator("h1")).ToHaveTextAsync("Open-source licences");
        await _page.GetByRole(AriaRole.Link, new() { Name = "Back" }).ClickAsync();
        await Assertions.Expect(_page.Locator("h1")).ToHaveTextAsync("About neapnote");
        await Assertions.Expect(_page.Locator("footer.about__footer")).ToHaveTextAsync("Made with love");
    }

    [E2EFact]
    public async Task The_health_connect_route_starts_at_its_section()
    {
        await _page.GotoAsync(host.BaseUrl + "/settings/health/privacy");

        await _page.WaitForFunctionAsync(
            "() => { const h = document.getElementById('health-connect'); return h !== null && window.scrollY > 0 && Math.abs(h.getBoundingClientRect().top) < 40; }",
            null, new() { Timeout = 30_000 });
        await Assertions.Expect(_page.GetByRole(AriaRole.Link, new() { Name = "Back" })).ToHaveAttributeAsync("href", "settings/health");
    }

    // The smallest contrast between the text of an outside link and the first solid background behind it. A color from
    // color-mix() comes as color(srgb r g b) with channels from 0 to 1.
    private const string LinkContrast = """
        () => {
            const rgb = (c) => c.startsWith("color(srgb") ? c.match(/[\d.]+/g).map((v, i) => i < 3 ? Number(v) * 255 : Number(v)) : c.match(/[\d.]+/g).map(Number);
            const lum = (c) => { const [r, g, b] = c.slice(0, 3).map(v => { v /= 255; return v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; }); return 0.2126 * r + 0.7152 * g + 0.0722 * b; };
            let min = 99;
            for (const text of document.querySelectorAll("a.ext-link .ext-link__address, a.ext-row .info-row__value")) {
                let back = text;
                let behind = rgb(getComputedStyle(back).backgroundColor);
                while (behind.length === 4 && behind[3] === 0) { back = back.parentElement; behind = rgb(getComputedStyle(back).backgroundColor); }
                const [a, b] = [lum(rgb(getComputedStyle(text).color)), lum(behind)].sort((x, y) => y - x);
                min = Math.min(min, (a + 0.05) / (b + 0.05));
            }
            return min;
        }
        """;

    [E2EFact]
    public async Task About_links_lead_only_to_the_project_and_are_large_and_legible_in_both_themes()
    {
        await _page.GotoAsync(host.BaseUrl + "/settings/about");
        // The prerendered page is replaced once the app runs; wait until the running page shows all four links.
        await _page.WaitForFunctionAsync("() => window.Blazor !== undefined && document.querySelectorAll('a[href*=\":\"]').length === 4",
            null, new() { Timeout = 30_000 });
        await _page.WaitForTimeoutAsync(500);
        await _page.WaitForFunctionAsync("() => document.querySelectorAll('a[href*=\":\"]').length === 4", null, new() { Timeout = 30_000 });

        // Read, never clicked: a click would load the website from the network.
        var targets = await _page.EvaluateAsync<string[]>(
            "() => [...document.querySelectorAll('a[href*=\":\"]')].map(a => a.getAttribute('href'))");
        Assert.Equal(
            ["https://neapnote.github.io/security", "mailto:neapnote@proton.me", "https://neapnote.github.io/disclosure", "https://neapnote.github.io/"],
            targets);

        foreach (var theme in new[] { "dark", "light" })
        {
            await _page.EvaluateAsync("theme => { document.documentElement.dataset.theme = theme; }", theme);
            var lowest = await _page.EvaluateAsync<double>(
                "() => Math.min(...[...document.querySelectorAll('a[href*=\":\"]')].map(a => a.getBoundingClientRect().height))");
            Assert.True(lowest >= 48, theme + ": a link is only " + lowest + " px high");
            var contrast = await _page.EvaluateAsync<double>(LinkContrast);
            Assert.True(contrast >= 4.5, theme + ": link contrast " + contrast);
        }

        // The address breaks after a slash, never inside "disclosure".
        var pieces = await _page.EvaluateAsync<int>("""
            () => {
                const value = document.querySelector(".about__disclosure .info-row__value");
                const node = [...value.childNodes].filter(n => n.nodeType === 3 && n.textContent.includes("disclosure"))[0];
                const range = document.createRange();
                range.setStart(node, node.textContent.indexOf("disclosure"));
                range.setEnd(node, node.textContent.indexOf("disclosure") + "disclosure".length);
                return range.getClientRects().length;
            }
            """);
        Assert.Equal(1, pieces);
    }

    [E2EFact]
    public async Task A_jump_to_the_health_connect_section_shows_its_heading_below_the_status_bar()
    {
        await _page.GotoAsync(host.BaseUrl + "/settings/health/privacy");
        await _page.WaitForFunctionAsync("() => document.getElementById('health-connect') !== null && window.scrollY > 0",
            null, new() { Timeout = 30_000 });

        // As on a phone: a status bar of 48 px, covered by the fading strip at the top.
        var top = await _page.EvaluateAsync<double>("""
            () => {
                document.documentElement.style.setProperty("--safe-top", "48px");
                const heading = document.getElementById("health-connect");
                heading.scrollIntoView({ block: "start" });
                return heading.getBoundingClientRect().top;
            }
            """);

        Assert.InRange(top, 48, 100);
    }
}
