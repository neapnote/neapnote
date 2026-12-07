using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Entries;
using Neapnote.Core.Platform;
using AnalysisPage = Neapnote.Ui.Pages.Analysis;

namespace Neapnote.Ui.Tests.Analysis;

/// <summary>The analysis logs counts and durations, never a feature key, a day or a value.</summary>
public class AnalysisLoggingTests : UiTestContext
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private readonly CapturingLoggerProvider _logs = new();

    public AnalysisLoggingTests()
    {
        Services.AddSingleton<ILoggerProvider>(_logs);
        for (var i = 1; i <= 40; i++)
        {
            var day = Clock.Today().AddDays(-i);
            var entry = Entry.Create(day, new SleepPayload { Quality = 1 + i % 5, DurationMinutes = 300 + i }, Clock);
            EntryRepository.Entries[entry.Id] = entry;
        }

        foreach (var ago in new[] { 5, 15, 25, 35 })
        {
            var start = new DateTimeOffset(Clock.Today().AddDays(-ago).ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero);
            var crash = Entry.Create(Clock.Today().AddDays(-ago), new CrashPayload { StartUtc = start, EndUtc = start.AddHours(2) }, Clock);
            EntryRepository.Entries[crash.Id] = crash;
        }
    }

    private void AssertNoData()
    {
        foreach (var (message, values, exception) in _logs.Entries)
        {
            Assert.Null(exception);
            foreach (var text in values.Append(message).OfType<string>())
            {
                Assert.DoesNotContain("sleep", text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("quality", text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(".low", text, StringComparison.Ordinal);
                Assert.DoesNotContain("2026", text, StringComparison.Ordinal);
                Assert.DoesNotContain("disk full", text, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void A_run_logs_counts_and_durations_and_a_second_one_the_cache_hit()
    {
        var first = Render<AnalysisPage>();
        first.WaitForAssertion(() => Assert.NotEmpty(first.FindAll(".analysis-lock, .analysis-empty, .hint")), Timeout);
        var second = Render<AnalysisPage>();
        second.WaitForAssertion(() => Assert.NotEmpty(second.FindAll(".analysis-lock, .analysis-empty, .hint")), Timeout);

        var messages = _logs.Entries.Select(e => e.Message).Where(m => m.StartsWith("Analysis", StringComparison.Ordinal)).ToList();
        Assert.Contains(messages, m => m.StartsWith("Analysis loaded 44 entries (0 unreadable) and 0 health days", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("Analysis computed ", StringComparison.Ordinal));
        Assert.Contains(messages, m => System.Text.RegularExpressions.Regex.IsMatch(m, @"^Analysis built \d+ crash reviews in \d+ ms$"));
        Assert.Single(messages, m => m.StartsWith("Analysis taken from the cache", StringComparison.Ordinal));
        AssertNoData();
    }

    [Fact]
    public void A_failure_logs_only_its_type()
    {
        EntryRepository.FailWith = new InvalidOperationException("disk full");

        var cut = Render<AnalysisPage>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")), Timeout);

        Assert.Contains(_logs.Entries, e => e.Message == "Analysis failed with InvalidOperationException");
        AssertNoData();
    }
}
