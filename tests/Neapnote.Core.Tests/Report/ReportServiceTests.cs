using Neapnote.Core.Analysis;
using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;
using Neapnote.Core.Report;
using Neapnote.Core.Settings;
using Neapnote.Core.Storage;
using Neapnote.Core.Tests.Fakes;
using static Neapnote.Core.Tests.Report.ReportTestData;

namespace Neapnote.Core.Tests.Report;

public class ReportServiceTests
{
    private readonly FakeClock _clock = new(Now);
    private readonly InMemoryEntryRepository _entries = new();
    private readonly AppSettingsService _settings;
    private readonly ReportService _service;

    public ReportServiceTests()
    {
        var repository = new FakeSettingsRepository();
        var entryChanges = new EntryChanges();
        var healthChanges = new HealthValueChanges();
        var healthSettings = new HealthSettingsStore(repository, healthChanges);
        var days = new HealthDayStore(new InMemoryHealthSampleRepository(), new InMemoryHealthDayRepository(healthChanges),
            healthSettings, _clock);
        _settings = new AppSettingsService(repository, _clock);
        var analysis = new AnalysisService(_entries, days, healthSettings, _settings, _clock, entryChanges, healthChanges);
        _service = new ReportService(_entries, days, healthSettings, analysis, _settings, _clock);

        var data = new ReportTestData()
            .Add(D(11, 10), new EnergyPayload { Overall = 4 })
            .Add(D(11, 11), new NotePayload { Text = "SECRET-NOTE" })
            .Add(D(9, 1), new EnergyPayload { Overall = 1 })
            .Crash(D(8, 1), D(8, 2));
        foreach (var entry in data.Entries)
        {
            _entries.Entries[entry.Id] = entry;
        }
    }

    [Fact]
    public async Task The_period_ends_today_and_holds_every_crash()
    {
        var report = await _service.LoadAsync(new ReportRequest(30, All, IncludeHints: false, IncludeNotes: false));

        Assert.Equal(Today, report.To);
        Assert.Equal(Today.AddDays(-29), report.From);
        Assert.Single(report.Window.Crashes); // the crash of August is read, though it lies before the period
        Assert.Equal(1, report.Figures.RecordedDays);
        Assert.Null(report.Analysis);
        Assert.Empty(report.Hints);
    }

    [Fact]
    public async Task Notes_are_read_only_with_the_option()
    {
        var without = await _service.LoadAsync(new ReportRequest(30, All, IncludeHints: false, IncludeNotes: false));

        Assert.DoesNotContain(ModuleId.Note, _entries.LastRangeOfModules!.Value.Modules);
        Assert.DoesNotContain(without.Window.Entries, e => e.Module == ModuleId.Note);
        Assert.Empty(without.Notes);

        var with = await _service.LoadAsync(new ReportRequest(30, All, IncludeHints: false, IncludeNotes: true));

        Assert.Contains(ModuleId.Note, _entries.LastRangeOfModules!.Value.Modules);
        Assert.Equal([new ReportNote(D(11, 11), ReportNoteKind.Note, "SECRET-NOTE")], with.Notes);
    }

    [Fact]
    public async Task Hints_come_from_the_analysis_and_count_hidden_features()
    {
        await _settings.EnsureLoadedAsync();
        await _settings.UpdatePreferencesAsync(p => p with { HiddenAnalysisFeatures = ["sleep.quality", "strain.overall"] });

        var report = await _service.LoadAsync(new ReportRequest(90, All, IncludeHints: true, IncludeNotes: false));

        Assert.NotNull(report.Analysis);
        Assert.Equal(2, report.HiddenFeatures);
        Assert.Equal(D(9, 1), report.Analysis!.Result.FirstRecordedDay);
    }

    [Fact]
    public async Task Each_unreadable_entry_counts_once_whether_the_report_or_its_hints_miss_it()
    {
        _entries.UnreadableRecords.Add(("crash-read-by-both", D(1, 3), ModuleId.Crash));
        _entries.UnreadableRecords.Add(("energy-before-the-period", D(3, 1), ModuleId.Energy));
        _entries.UnreadableRecords.Add(("note-in-the-period", D(11, 12), ModuleId.Note));

        var withHints = await _service.LoadAsync(new ReportRequest(30, All, IncludeHints: true, IncludeNotes: true));
        var withoutHints = await _service.LoadAsync(new ReportRequest(30, All, IncludeHints: false, IncludeNotes: true));

        Assert.Equal(3, withHints.SkippedEntries);
        Assert.Equal(2, withoutHints.SkippedEntries);
    }

    [Fact]
    public async Task A_period_outside_the_choices_is_refused()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.LoadAsync(new ReportRequest(60, All, IncludeHints: false, IncludeNotes: false)));
    }
}
