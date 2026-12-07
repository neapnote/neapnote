namespace Neapnote.E2E.Tests;

/// <summary>The day picker sheet on a 360 px phone: every day is a touch target of at least 48 × 48 px.</summary>
[Collection(SliderDevHostCollection.Name)]
public sealed class DayPickerTests(SliderDevHostFixture host)
{
    [E2EFact]
    public async Task Every_day_is_at_least_48_px_wide_and_high()
    {
        var page = await host.NewPhonePageAsync();
        try
        {
            await page.GotoAsync(host.BaseUrl + "/");
            var input = page.Locator(".day-bar__input");
            await input.WaitForAsync();
            // The button is wired up after the first interactive render; until then a tap opens nothing.
            for (var attempt = 0; attempt < 40 && await page.Locator(".day-picker__day").CountAsync() == 0; attempt++)
            {
                await input.ClickAsync();
                await page.WaitForTimeoutAsync(250);
            }

            var smallest = await page.EvaluateAsync<double[]>("""
                () => {
                    const boxes = [...document.querySelectorAll(".day-picker__day")].map(b => b.getBoundingClientRect());
                    return [boxes.length, Math.min(...boxes.map(b => b.width)), Math.min(...boxes.map(b => b.height))];
                }
                """);

            Assert.True(smallest[0] >= 28, "days: " + smallest[0]);
            Assert.True(smallest[1] >= 47.99, "width: " + smallest[1]);
            Assert.True(smallest[2] >= 47.99, "height: " + smallest[2]);
        }
        finally
        {
            await page.Context.DisposeAsync();
        }
    }
}
