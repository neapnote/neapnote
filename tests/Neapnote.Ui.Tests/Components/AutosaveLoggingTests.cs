using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Core.Storage;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Components;

/// <summary>A failed autosave is logged with its error type only, never with the module.</summary>
public class AutosaveLoggingTests : UiTestContext
{
    private const string Sentinel = "SENTINEL-NOTE-77e2c1";

    [Fact]
    public async Task A_failed_autosave_logs_no_module_key_and_no_text()
    {
        var logs = new CapturingLoggerProvider();
        Services.AddSingleton<ILoggerProvider>(logs);
        Services.AddSingleton<IEntryRepository>(new FailingRepository());

        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = m.Module == ModuleId.Note })
            .ToList());
        var cut = Render<Home>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("textarea")));

        cut.Find("textarea").Input(Sentinel);
        cut.Find("textarea").Blur();

        cut.WaitForAssertion(() => Assert.Contains(logs.Entries, l => l.Message.Contains("Autosave failed")), TimeSpan.FromSeconds(5));
        foreach (var (message, values, _) in logs.Entries)
        {
            foreach (var text in values.Append(message).OfType<string>())
            {
                Assert.DoesNotContain("note", text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(Sentinel, text, StringComparison.Ordinal);
            }
        }
    }

    private sealed class FailingRepository : IEntryRepository
    {
        public Task SaveAsync(Entry entry, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("disk full");

        public Task<Entry?> GetAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<Entry?>(null);

        public Task<EntryQueryResult> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
            Task.FromResult(new EntryQueryResult([]));

        public Task<EntryQueryResult> GetRangeWithModuleAsync(DateOnly from, DateOnly to, ModuleId module,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new EntryQueryResult([]));

        public Task<EntryQueryResult> GetRangeOfModulesAsync(DateOnly from, DateOnly to,
            IReadOnlyCollection<ModuleId> modules, ModuleId always, CancellationToken cancellationToken = default) =>
            Task.FromResult(new EntryQueryResult([]));

        public Task<EntryQueryResult> GetModuleAsync(ModuleId module, DateOnly? from = null, DateOnly? to = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new EntryQueryResult([]));

        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }
}
