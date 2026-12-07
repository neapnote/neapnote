using System.Globalization;
using System.Text.RegularExpressions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Entries;
using Neapnote.Ui.Crash;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Localization;

/// <summary>
/// Dates, times and numbers follow the chosen language, not the culture of the thread. In the app, Blazor renders on
/// the Android main thread, which keeps the device language from the start; these tests put the thread on that.
/// </summary>
public sealed partial class FormattingCultureTests : UiTestContext, IDisposable
{
    private readonly CultureInfo _previous = CultureInfo.CurrentCulture;
    private readonly CultureInfo _previousUi = CultureInfo.CurrentUICulture;

    public FormattingCultureTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
    }

    void IDisposable.Dispose()
    {
        CultureInfo.CurrentCulture = _previous;
        CultureInfo.CurrentUICulture = _previousUi;
    }

    [Fact]
    public async Task The_day_bar_of_today_shows_the_date_in_the_chosen_language()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Culture = "de" });

        var cut = Render<Home>();

        cut.WaitForAssertion(() => Assert.Equal("28. Okt.", cut.Find(".day-bar__text").TextContent));
    }

    [Fact]
    public async Task Crash_times_follow_the_chosen_language()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Culture = "de" });
        var start = new DateTimeOffset(2026, 10, 28, 8, 10, 0, TimeSpan.Zero);
        var running = Entry.Create(new DateOnly(2026, 10, 28), new CrashPayload { StartUtc = start }, Clock);

        var text = Services.GetRequiredService<CrashText>().Since(running);

        Assert.Equal("Crash läuft seit 08:10", text);
    }

    [Fact]
    public async Task A_change_of_the_language_applies_to_crash_times_right_away()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Culture = "de" });
        var start = new DateTimeOffset(2026, 10, 28, 14, 20, 0, TimeSpan.Zero);
        var running = Entry.Create(new DateOnly(2026, 10, 28), new CrashPayload { StartUtc = start }, Clock);
        var texts = Services.GetRequiredService<CrashText>();
        Assert.Equal("Crash läuft seit 14:20", texts.Since(running));

        await Settings.UpdatePreferencesAsync(p => p with { Culture = "en" });

        // "2:20 PM" with the narrow space that ICU puts before the day period.
        var english = new TimeOnly(14, 20).ToString("t", CultureInfo.GetCultureInfo("en"));
        Assert.Equal($"Crash running since {english}", texts.Since(running));
    }

    [Theory]
    [InlineData("de", "Di. 14:20 – Mi. 06:00")]
    [InlineData("es", "mar 14:20 – mié 6:00")]
    public async Task A_crash_row_names_the_days_in_the_chosen_language(string culture, string expected)
    {
        await Settings.EnsureLoadedAsync();
        await Settings.UpdatePreferencesAsync(p => p with { Culture = culture });
        var crash = Entry.Create(new DateOnly(2026, 10, 27), new CrashPayload
        {
            StartUtc = new DateTimeOffset(2026, 10, 27, 14, 20, 0, TimeSpan.Zero),
            EndUtc = new DateTimeOffset(2026, 10, 28, 6, 0, 0, TimeSpan.Zero),
        }, Clock);

        Assert.Equal(expected, Services.GetRequiredService<CrashText>().Row(crash));
    }

    /// <summary>The culture of the thread is not the chosen language; only the lookups of resources may set it for a moment.</summary>
    [Fact]
    public void The_ui_never_formats_with_the_culture_of_the_thread()
    {
        var root = Path.Combine(RepositoryRoot(), "src", "Neapnote.Ui");
        var offenders = Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => !AllowedFiles.Contains(Path.GetFileName(f)))
            .Where(f => ThreadCulture().IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(root, f))
            .ToList();

        Assert.Empty(offenders);
    }

    // These read the system language or set the culture around a resource lookup and put it back.
    private static readonly string[] AllowedFiles = ["CultureScopedLocalizer.cs", "CultureService.cs", "ReminderTexts.cs"];

    [GeneratedRegex(@"CultureInfo\.Current(UI)?Culture")]
    private static partial Regex ThreadCulture();

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Neapnote.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new FileNotFoundException("Neapnote.slnx");
    }
}
