using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.DevTools.Seed;

namespace Neapnote.DevTools.Tests;

public class SeedWriterTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 31, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryEntryRepository _entries = new();
    private readonly AppSettingsService _settings;
    private readonly SeedWriter _writer;

    public SeedWriterTests()
    {
        var clock = new FakeClock(Now, TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));
        _settings = new AppSettingsService(new InMemorySettingsRepository(), clock);
        _writer = new SeedWriter(_entries, _settings, clock);
    }

    [Fact]
    public async Task It_writes_validated_entries_into_an_empty_store()
    {
        var result = await _writer.WriteAsync(60, 1, replaceExisting: false, enableAllModules: true);

        Assert.Equal(SeedOutcome.Written, result.Outcome);
        Assert.Equal(_entries.Entries.Count, result.Written);
        Assert.True(result.Written > 100);
        Assert.All(_entries.Entries.Values, e => Assert.Empty(e.Payload.GetInvalidFields()));
    }

    [Fact]
    public async Task It_deletes_nothing_without_confirmation()
    {
        await _writer.WriteAsync(30, 1, false, true);
        var before = _entries.Entries.Keys.ToHashSet();

        var result = await _writer.WriteAsync(30, 2, replaceExisting: false, enableAllModules: true);

        Assert.Equal(SeedOutcome.ExistingData, result.Outcome);
        Assert.Equal(0, _entries.Deletes);
        Assert.Equal(before, _entries.Entries.Keys.ToHashSet());
    }

    [Fact]
    public async Task Replacing_removes_the_old_entries_and_writes_the_new_ones()
    {
        await _writer.WriteAsync(30, 1, false, true);
        var old = _entries.Entries.Count;

        var result = await _writer.WriteAsync(30, 1, replaceExisting: true, enableAllModules: true);

        Assert.Equal(old, result.Deleted);
        Assert.Equal(result.Written, _entries.Entries.Count);
    }

    [Fact]
    public async Task The_same_seed_gives_the_same_entries_again_even_with_new_tag_ids_unused()
    {
        await _writer.WriteAsync(30, 5, false, true);
        var first = _entries.Entries.Values.Select(e => (e.Id, e.Day, e.Module)).OrderBy(x => x.Id).ToList();

        await _writer.WriteAsync(30, 5, true, true);
        var second = _entries.Entries.Values.Select(e => (e.Id, e.Day, e.Module)).OrderBy(x => x.Id).ToList();

        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Unreadable_entries_are_reported_and_not_touched()
    {
        _entries.Unreadable = 3;

        var result = await _writer.WriteAsync(14, 1, false, false);

        Assert.Equal(3, result.Unreadable);
        Assert.Equal(0, _entries.Deletes);
    }

    [Fact]
    public async Task Tags_are_created_once_and_hidden_as_planned()
    {
        await _writer.WriteAsync(30, 1, false, true);
        await _writer.WriteAsync(30, 1, true, true);

        var custom = _settings.Current.CustomTags;
        Assert.Equal(SeedTags.Custom.Count, custom.Count);
        foreach (var tag in SeedTags.Custom)
        {
            Assert.Equal(tag.Hidden, custom.Single(t => t.Label == tag.Name).Hidden);
        }

        foreach (var hidden in SeedTags.HiddenCatalog)
        {
            Assert.True(_settings.Current.IsTagHidden(hidden.Module, hidden.FieldKey, hidden.TagId));
        }
    }

    [Fact]
    public async Task All_modules_are_turned_on_only_when_asked()
    {
        await _writer.WriteAsync(14, 1, false, enableAllModules: false);
        Assert.Contains(_settings.Current.Modules, m => !m.Enabled);

        await _writer.WriteAsync(14, 1, true, enableAllModules: true);
        Assert.All(_settings.Current.Modules, m => Assert.True(m.Enabled));
        Assert.Equal(Enum.GetValues<ModuleId>().Length, _settings.Current.Modules.Count);
    }

    [Fact]
    public async Task Progress_is_reported_per_phase_with_the_number_of_entries()
    {
        var reports = new List<SeedProgress>();
        var result = await _writer.WriteAsync(30, 1, false, true, new SyncProgress(reports.Add));

        var writing = reports.Where(r => r.Phase == SeedPhase.Writing).ToList();
        Assert.NotEmpty(writing);
        Assert.All(writing, r => Assert.Equal(result.Written, r.Total));
        Assert.Equal(0, writing[0].Done);
        Assert.Contains(reports, r => r.Phase == SeedPhase.Tags);
        Assert.Contains(reports, r => r.Phase == SeedPhase.Modules);
        Assert.True(reports.IndexOf(reports.First(r => r.Phase == SeedPhase.Tags)) < reports.IndexOf(writing[0]));
    }

    private sealed class SyncProgress(Action<SeedProgress> report) : IProgress<SeedProgress>
    {
        public void Report(SeedProgress value) => report(value);
    }
}
